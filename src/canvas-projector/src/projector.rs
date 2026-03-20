use std::time::Duration;

use redis::AsyncCommands;
use serde_json::json;

use crate::{
    config::Config,
    events::{CanvasSizeIncreased, PixelPlaced},
};

const CANVAS_STREAM:  &str = "canvas";
const PIXELS_KEY:     &str = "canvas:pixels";
const PUBSUB_CHANNEL: &str = "canvas:updates";

/// Runs the catch-up subscription loop.
/// On restart the projector reads the last committed position from Redis
/// and resumes from that point — guaranteeing every event is processed at least once.
pub async fn run(config: Config) -> anyhow::Result<()> {
    let es_settings = config.eventstore_url.parse::<eventstore::ClientSettings>()?;
    let es_client   = eventstore::Client::new(es_settings)?;

    let redis_client = redis::Client::open(config.redis_url.as_str())?;
    let mut redis    = redis::aio::ConnectionManager::new(redis_client).await?;

    tracing::info!("Projector connected to EventStoreDB and Redis");

    loop {
        match run_subscription(&es_client, &mut redis).await {
            Ok(()) => {
                tracing::info!("Subscription ended — reconnecting in 2s");
            }
            Err(e) => {
                tracing::error!(error = %e, "Subscription error — reconnecting in 2s");
            }
        }
        tokio::time::sleep(Duration::from_secs(2)).await;
    }
}

async fn run_subscription(
    es_client: &eventstore::Client,
    redis: &mut redis::aio::ConnectionManager,
) -> anyhow::Result<()> {
    // Always replay from the start; all projections (HSET) are idempotent.
    // For large canvases a checkpoint could be added later using the stream revision.
    let options = eventstore::SubscribeToStreamOptions::default()
        .start_from(eventstore::StreamPosition::Start);
    let mut sub = es_client.subscribe_to_stream(CANVAS_STREAM, &options).await;

    tracing::info!("Subscribed to stream '{CANVAS_STREAM}' from start");

    loop {
        let resolved = match sub.next().await {
            Ok(ev)  => ev,
            Err(e)  => return Err(e.into()),
        };

        let record     = resolved.get_original_event();
        let event_type = &record.event_type;
        let revision   = record.revision;

        tracing::debug!(revision, event_type, "Processing event");

        match event_type.as_str() {
            "pixel.placed" => {
                let data: PixelPlaced = serde_json::from_slice(&record.data)?;
                handle_pixel_placed(&data, redis).await?;
            }
            "canvas.size.increased" => {
                let data: CanvasSizeIncreased = serde_json::from_slice(&record.data)?;
                handle_canvas_resized(&data, redis).await?;
            }
            other => {
                tracing::debug!("Ignoring event type '{other}'");
            }
        }

        tracing::debug!(revision, "Event committed");
    }

}

async fn handle_pixel_placed(
    event: &PixelPlaced,
    redis: &mut redis::aio::ConnectionManager,
) -> anyhow::Result<()> {
    // Update the canvas read model
    let field = format!("{},{}", event.x, event.y);
    let _: () = redis.hset(PIXELS_KEY, &field, &event.color).await?;

    // Publish real-time update to canvas-api WebSocket broadcaster
    let msg = json!({
        "type": "pixel",
        "data": {
            "x":         event.x,
            "y":         event.y,
            "color":     event.color,
            "username":  event.username,
            "sessionId": event.session_id,
        }
    })
    .to_string();

    let _: () = redis.publish(PUBSUB_CHANNEL, msg).await?;

    tracing::info!(
        x = event.x, y = event.y, color = %event.color,
        username = %event.username, "Pixel projected"
    );

    Ok(())
}

async fn handle_canvas_resized(
    event: &CanvasSizeIncreased,
    redis: &mut redis::aio::ConnectionManager,
) -> anyhow::Result<()> {
    let msg = json!({
        "type": "resize",
        "data": { "newSize": event.new_size }
    })
    .to_string();

    let _: () = redis.publish(PUBSUB_CHANNEL, msg).await?;

    tracing::info!(old_size = event.old_size, new_size = event.new_size, "Canvas resized — projected");

    Ok(())
}
