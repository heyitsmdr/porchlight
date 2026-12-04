# Porchlight

An online life game for PC, played from an overhead camera. Players live in neighborhoods of up to 50 households. On the surface it is cozy: gardening, mail and trading with neighbors. Underneath, power, water, production chains and elected governments are intertwined systems that open up as players get curious.

The game can be played actively, or passively in a small glance window on a second monitor. The world keeps running while you're away.

## Status

Prototype. The first end-to-end slice runs: a Go server simulates one neighborhood with one plot, and the Unity client connects to it to plant and harvest tomatoes that grow in real time on the server. Everything uses placeholder shapes, and the server keeps state in memory only.

## Technology

- **Client:** Unity 6.6 with URP, for PC (Windows first). It moves to Unity 6.7 LTS when that ships.
- **Server:** Go. The server owns the persistent world simulation and is the source of truth. The client renders state and sends player actions.
- **Protocol:** Protocol Buffers over WebSocket. The schema lives in `proto/`, and both sides' code is generated from it.

See [docs/architecture.md](docs/architecture.md) for details and open technical decisions.

## Documentation

| Document | Contents |
| --- | --- |
| [docs/game-design.md](docs/game-design.md) | Game design: vision, world structure, systems, and open questions |
| [docs/architecture.md](docs/architecture.md) | Repository layout, technology choices, and client/server boundaries |
| [CLAUDE.md](CLAUDE.md) | How Claude works in this repository and keeps the docs current |

## Repository layout

```
Porchlight/
├── CLAUDE.md
├── README.md
├── client/          Unity project (scripts in client/Assets/Porchlight/)
├── server/          Go module: neighborhood server and simulation
├── proto/           Protobuf schema shared by client and server
├── tools/           Code generation script
└── docs/
    ├── game-design.md
    └── architecture.md
```

The architecture doc has the full layout.

## Getting started

1. Install [Git LFS](https://git-lfs.com/) and run `git lfs install` once.
2. Clone the repository.
3. Install [Go](https://go.dev/) 1.27 or later (`winget install GoLang.Go`).
4. Start the server from `server/`:
   ```
   go run ./cmd/neighborhood -grow 30s
   ```
   `-grow` sets how long a tomato takes to ripen (default 2 minutes). Run with `-h` for other flags.
5. Open `client/` in Unity Hub with Unity 6.6 (6000.6.0f1), open `Assets/Porchlight/Scenes/Prototype.unity` and press Play.

Controls: WASD to move, hold right mouse to turn the camera, scroll to zoom. Right-click a tile for its actions, or double-click it to plant or harvest.

### Changing the protocol

Edit `proto/porchlight/v1/messages.proto`, then run `tools/gen-proto.ps1`. It needs `protoc` (`winget install Google.Protobuf`) and `protoc-gen-go` (`go install google.golang.org/protobuf/cmd/protoc-gen-go@latest`). Keep the Unity `Google.Protobuf` DLL version in step with `protoc`; see `client/Assets/Plugins/Google.Protobuf/README.md`.
