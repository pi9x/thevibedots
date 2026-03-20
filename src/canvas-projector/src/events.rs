use serde::Deserialize;

/// Matches canvas-api's PixelPlacedEvent record
#[derive(Deserialize, Debug)]
#[serde(rename_all = "PascalCase")]
pub struct PixelPlaced {
    pub event_id:    String,
    pub session_id:  String,
    pub username:    String,
    pub x:           i64,
    pub y:           i64,
    pub color:       String,
    pub canvas_size: i64,
}

/// Matches canvas-api's CanvasSizeIncreasedEvent record
#[derive(Deserialize, Debug)]
#[serde(rename_all = "PascalCase")]
pub struct CanvasSizeIncreased {
    pub old_size: i64,
    pub new_size: i64,
}
