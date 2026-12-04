# Porchlight — Architecture

Last updated: 2026-12-04

> This file describes how the repository and the running game are put together. Gameplay design lives in [game-design.md](game-design.md). Items marked **Proposed** are not yet agreed.

## Current state

The repository holds the design docs and an empty Unity project created from the Universal 3D template. There is no game code or server code yet.

```
Porchlight/
├── CLAUDE.md              Instructions for working on the repo with Claude
├── README.md              Project overview
├── .gitignore             Ignores Unity's generated folders and IDE files
├── .gitattributes         Line endings, Unity YAML merge, Git LFS rules
├── client/                Unity project (Assets/, Packages/, ProjectSettings/)
└── docs/
    ├── game-design.md     Game design, source of truth for gameplay
    └── architecture.md    This file
```

## System overview

Porchlight is a client/server game. Unity draws the world and sends player actions. A Go server runs the persistent world simulation for each neighborhood and is the source of truth.

```mermaid
flowchart LR
  subgraph PC["Player's PC"]
    Client["<b>Unity client</b><br/>Rendering, camera, input<br/>UI, glance mode<br/>Robot block editor"]
  end
  subgraph Backend["Project-owned servers"]
    NS["<b>Neighborhood server (Go)</b><br/>Hosts many neighborhoods<br/>Ticks each simulation"]
    Shared["<b>Shared services</b><br/>Accounts, zone/region markets<br/>Cross-neighborhood mail, elections"]
    DB[("Persistent storage")]
  end
  Client -- "player intents" --> NS
  NS -- "world state updates" --> Client
  NS <--> Shared
  NS --> DB
  Shared --> DB
```

### Responsibilities

**Decided**

- **Unity client (PC):** rendering, the overhead camera, WASD movement, right-click context menus and double-click interactions, UI, and glance mode.
- **Server:** power, water, the economy, mail, rent and votes run as one persistent simulation on the server, not inside Unity. The world keeps running while players are away.

**Proposed**

- One server process hosts many neighborhoods, each in its own goroutine with its own tick loop and state. A few thousand players means roughly a hundred neighborhoods, which fits on a couple of modest machines. This keeps the process count low, makes calls between neighborhoods on the same machine cheap, and turns moving a neighborhood into "snapshot here, load there."
- A neighborhood shares no in-memory state with its neighbors, so any neighborhood can be moved to another process without code changes.
- Things that span neighborhoods (accounts, zone and region markets, cross-zone mail, zone and region governments) live in shared services rather than any one neighborhood server.
- Garden robot programs run on the neighborhood server in a sandbox with a step budget per tick.
- The client is a thin view: it never decides game outcomes, only predicts cosmetic things like the player's own movement.

## Technology

**Decided**

- **Client engine:** Unity, targeting PC (Windows first).
- **Unity version:** Unity 6.6 (6000.6.0f1). It is the last update release before 6.7 LTS, which is due in Q4 2026. Move the project to 6.7 LTS once it ships, because 6.6 stops getting fixes then.
- **Rendering:** Universal Render Pipeline (URP), from the Universal 3D template. It suits a stylized overhead view and runs on modest PCs.
- **Asset serialization:** Force Text, so scenes, prefabs and settings are YAML that git can diff and merge.
- **Version control:** git, with Git LFS for large binaries (images, models, audio, video, fonts). Unity Version Control is not used.
- **Editor tooling:** Unity's AI Assistant package (`com.unity.ai.assistant`) supplies Unity's MCP server, so Claude can work in the Editor directly. That server needs the project connected to Unity Cloud and a Unity subscription or a Unity AI trial. It is an Editor-only tool and is not part of the shipped game.
- **Backend:** written in Go and owned by the project, independent of Unity's hosting services. The simulation ticks slowly with no twitchy combat, so it needs no game engine. Go was chosen over a plain .NET server because the project lead knows Go well and the server is the part that runs 24/7 and holds persistent state. Go was chosen over Unity dedicated server builds because those are heavy per process and built for real-time match sessions rather than a persistent world.
- **Client/server contract:** the client and server share no code. They agree through a schema shared by both languages, from which the C# and Go types are generated.

**Proposed**

- **Input:** Unity Input System package (installed by the template), using its Tap and Hold interactions to separate right-click menus from camera drags.
- **Glance mode:** Run In Background enabled, a lowered frame rate, and a few Windows API calls to keep the window on top.
- **Schema format:** Protocol Buffers, generating C# for Unity and Go for the server.
- **Robot programs:** the server parses, validates and runs robot programs. The client sends a program as blocks or text and gets back the parsed rules or errors, so the scripting language is implemented once, in Go. Blocks and rules travel in the shared schema format.

## Repository layout

**Proposed**

```
Porchlight/
├── CLAUDE.md
├── docs/                  Design and architecture docs
├── client/                Unity project (Assets/, Packages/, ProjectSettings/)
│   └── Assets/Porchlight/ All project-authored assets and scripts, kept apart
│                          from third-party packages
├── server/                Go module: neighborhood server and shared services
│   ├── cmd/               One main package per binary
│   └── internal/          Simulation, networking, storage and other packages
└── proto/                 Protobuf schema, the contract between client and server
```

- Keeping the Unity project in `client/` rather than the repo root leaves room for the server and tools beside it.
- Generated code is written into each side (`client/Assets/Porchlight/Generated/` and a package under `server/internal/`) by one script, so the two sides can't drift apart.
- Unity scripts are split into assembly definitions per area (for example Core, Networking, UI, Gameplay) to keep compile times short and dependencies one-directional.
- `Assets/Porchlight/` is created along with the first project-authored asset or script. The template's sample content (`Scenes/`, `Settings/`, `TutorialInfo/`) stays where Unity put it for now.

## Open technical decisions

- [x] Unity version and render pipeline: Unity 6.6, moving to 6.7 LTS when it ships, with URP.
- [ ] Upgrade the client to Unity 6.7 LTS once it is released.
- [ ] Client/server transport (WebSocket, TCP or UDP) and confirming Protobuf as the schema format.
- [ ] How clients find the server hosting their neighborhood, and how neighborhoods move between machines.
- [ ] Persistent storage for world state (for example PostgreSQL) and how often neighborhoods snapshot.
- [ ] Authentication and accounts, and whether to integrate with Steam.
- [ ] The scripting language and sandbox for garden robot programs.
- [ ] Hosting and deployment for neighborhood servers.
