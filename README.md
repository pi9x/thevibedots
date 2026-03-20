# TheVibeDots

A collaborative pixel canvas where users place pixels on a shared, ever-growing grid. Built on event sourcing — all state derives from an immutable event log.

## How it works

Every pixel placement is an event appended to EventStoreDB. A Rust projector subscribes to that stream, builds the canvas state in Redis, and publishes updates to connected browsers over WebSocket in real time.

The canvas starts at 1×1 and grows automatically: when every cell on the current border (right column + bottom row) has been filled, the canvas expands to the next size.

## Architecture

```
Browser
  │  POST /api/v1/pixels
  │  WebSocket (server → client)
  ▼
canvas-api (.NET)
  │  append events
  ▼
EventStoreDB ──► canvas-projector (Rust)
                       │  update hash + publish
                       ▼
                     Redis
                       │  pub/sub
                       ▼
                 canvas-api → WebSocket clients
```

### Services

| Service | Tech | Role |
|---------|------|------|
| `canvas-api` | C#, .NET 10 | REST API, WebSocket server, static frontend |
| `canvas-projector` | Rust | Event subscription, Redis projection |
| EventStoreDB | — | Append-only event log (source of truth) |
| Redis | — | Read-side projection cache + pub/sub |

## Running locally

```bash
cp .env.example .env
docker-compose up --build
```

The app is available at `http://localhost:8080`.

## Development

### Canvas API

```bash
cd src/canvas-api
dotnet restore
dotnet run
```

### Canvas Projector

```bash
cd src/canvas-projector
cargo run
cargo test
cargo clippy
```

Both services default to `localhost` for EventStoreDB and Redis when running outside Docker.

## Configuration

See `.env.example` for all available environment variables and their defaults.
