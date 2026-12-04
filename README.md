# Porchlight

An online life game for PC, played from an overhead camera. Players live in neighborhoods of up to 50 households. On the surface it is cozy: gardening, mail and trading with neighbors. Underneath, power, water, production chains and elected governments are intertwined systems that open up as players get curious.

The game can be played actively, or passively in a small glance window on a second monitor. The world keeps running while you're away.

## Status

Early design. The repository currently holds design and architecture documents; no game code exists yet.

## Technology

- **Client:** Unity, for PC (Windows first).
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
└── docs/
    ├── game-design.md
    └── architecture.md
```

The planned layout, with `client/` (Unity), `server/` (Go) and `proto/` (shared schema), is described in the architecture doc.
