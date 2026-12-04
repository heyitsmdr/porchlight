# Porchlight

An online life game for PC, played from an overhead camera. Players live in neighborhoods of up to 50 households. On the surface it is cozy: gardening, mail and trading with neighbors. Underneath, power, water, production chains and elected governments are intertwined systems that open up as players get curious.

The game can be played actively, or passively in a small glance window on a second monitor. The world keeps running while you're away.

## Status

Early design. The repository holds the design and architecture documents and an empty Unity project in `client/`. No game code or server code exists yet.

## Technology

- **Client:** Unity 6.6 with URP, for PC (Windows first). It moves to Unity 6.7 LTS when that ships.
- **Server:** Go. The server owns the persistent world simulation and is the source of truth. The client renders state and sends player actions.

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
├── client/          Unity project
└── docs/
    ├── game-design.md
    └── architecture.md
```

The planned layout, which adds `server/` (Go) and `proto/` (shared schema), is described in the architecture doc.

## Getting started

1. Install [Git LFS](https://git-lfs.com/) and run `git lfs install` once.
2. Clone the repository.
3. Open `client/` in Unity Hub with Unity 6.6 (6000.6.0f1).
