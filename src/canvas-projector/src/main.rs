mod config;
mod error;
mod events;
mod projector;

use std::net::SocketAddr;

use axum::{routing::get, Router};
use tokio::net::TcpListener;
use tracing_subscriber::{layer::SubscriberExt, util::SubscriberInitExt, EnvFilter};

use config::Config;

#[tokio::main]
async fn main() -> anyhow::Result<()> {
    tracing_subscriber::registry()
        .with(EnvFilter::try_from_default_env()
            .unwrap_or_else(|_| "canvas_projector=info,info".into()))
        .with(tracing_subscriber::fmt::layer().json())
        .init();

    let config = Config::from_env()?;
    tracing::info!(config = ?config, "Starting canvas-projector");

    // Spawn health check HTTP server
    let port = config.port;
    tokio::spawn(async move {
        let app = Router::new()
            .route("/health", get(|| async { "ok" }));
        let addr: SocketAddr = ([0, 0, 0, 0], port).into();
        let listener = TcpListener::bind(addr).await.expect("failed to bind health port");
        tracing::info!("Health endpoint on :{port}");
        axum::serve(listener, app).await.expect("health server error");
    });

    // Run the event projection loop (restarts automatically on failure)
    projector::run(config).await
}
