# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

TheVibeDots is a collaborative pixel canvas using event sourcing. Users place pixels on a growing canvas; all state derives from an immutable event log in EventStoreDB, with Redis as the read-side projection cache.

## Commands

### Running the full stack
```bash
docker-compose up --build
```
The app is served at `http://localhost:8080`.

### Canvas API (.NET)
```bash
cd src/canvas-api
dotnet restore
dotnet run              # uses appsettings.json defaults (localhost EventStore + Redis)
dotnet publish -c Release -o /out --no-restore
```

### Canvas Projector (Rust)
```bash
cd src/canvas-projector
cargo build --release
cargo run               # uses localhost defaults via env vars
cargo test
cargo clippy
```

## Architecture

### Services
- **canvas-api** (C#, .NET 10, `src/canvas-api/`) — ASP.NET Core Minimal API serving REST endpoints, WebSocket connections, and static frontend assets. Writes events to EventStoreDB and reads state from Redis.
- **canvas-projector** (Rust, `src/canvas-projector/`) — Background service that subscribes to the EventStoreDB `canvas` stream from the beginning, projects events into Redis hashes, and publishes pixel updates to a Redis pub/sub channel.
- **EventStoreDB** — Append-only event log. The `canvas` stream is the single source of truth.
- **Redis** — Read-side projection (`canvas:pixels` hash) and real-time pub/sub (`canvas:updates` channel).

### Data flow for pixel placement
1. Client `POST /api/v1/pixels` with `{color}` + `X-Session-Id` header
2. API runs a Redis Lua script (`CanvasStateService.ClaimPositionLua`) to atomically claim the next canvas position; may emit a `CanvasSizeIncreasedEvent` if the border fills
3. API appends `PixelPlacedEvent` (and optionally `CanvasSizeIncreasedEvent`) to EventStoreDB
4. Rust projector receives the event, updates `canvas:pixels` hash, publishes to `canvas:updates`
5. `RedisPubSubListener` background service receives the pub/sub message and fans it out to all connected WebSocket clients
6. Browser draws the pixel via the WebSocket `pixel` message

### Canvas growth
- Starts at 1×1, grows as users fill the border (right column + bottom row = 2N−1 pixels)
- When the current border is full the canvas expands to (N+1)×(N+1); existing pixels stay in place
- Growth is enforced atomically in Redis via Lua script before events are written

### Event types (`src/canvas-api/Shared/Events.cs`)
- `PixelPlacedEvent` — sessionId, username, x, y, color, canvasSize, timestamp
- `SessionStartedEvent` — sessionId, username, timestamp
- `CanvasSizeIncreasedEvent` — oldSize, newSize, timestamp

### WebSocket protocol
Messages are JSON with a `type` field: `init` (full snapshot on connect), `pixel` (single pixel update), `resize` (canvas grew). The channel is server→client only.

### Key files
| File | Purpose |
|------|---------|
| `src/canvas-api/Shared/CanvasStateService.cs` | Redis state + Lua script for atomic position claiming |
| `src/canvas-api/Shared/RedisPubSubListener.cs` | Subscribes to Redis and pushes to WebSocket clients |
| `src/canvas-api/Shared/EventStoreService.cs` | EventStoreDB append/read helpers |
| `src/canvas-api/Features/Pixels/` | Pixel placement endpoint |
| `src/canvas-api/Features/Canvas/` | Canvas snapshot + WebSocket handler |
| `src/canvas-api/Features/Sessions/` | Session creation with random `{Adjective}{Animal}` usernames |
| `src/canvas-projector/src/projector.rs` | Event subscription and Redis projection logic |

## Configuration

**Canvas API** — `appsettings.json` defaults, overridden by env vars in docker-compose:
- `EventStore:ConnectionString` (default: `esdb://localhost:2113?tls=false`)
- `Redis:ConnectionString` (default: `localhost:6379`)

**Canvas Projector** — env vars (via `envy` crate):
- `EVENTSTORE_URL` (default: `esdb://localhost:2113?tls=false`)
- `REDIS_URL` (default: `redis://localhost:6379`)
- `PORT` (default: `8081`, health check only)
- `RUST_LOG` (default: `canvas_projector=info,info`)
