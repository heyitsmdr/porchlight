# Porchlight

Porchlight is an online life game for PC, built in Unity and played from an overhead camera. Players live in neighborhoods of up to 50 households, with cozy systems on the surface (gardening, mail, trading) and deep, intertwined systems underneath (power, water, production, politics). The world simulation runs on servers the project owns; Unity is the client.

## Key documents

| Document | What it holds |
| --- | --- |
| [docs/game-design.md](docs/game-design.md) | The game design. **Source of truth** for what the game is and how it plays. |
| [docs/architecture.md](docs/architecture.md) | Repository layout, technology choices, client/server boundaries, and open technical decisions. |

Read the relevant section of the design doc before building or changing a gameplay system, and the architecture doc before adding projects, folders, packages or services.

## Keeping the design doc current

Design decisions are made in conversation, so the design doc must be updated in the same conversation a decision is made. Do not leave decisions only in chat.

- **When a decision is made**, record it under the matching section's **Decided** list. If it was already listed under **Proposed**, move it rather than duplicating it.
- **When an idea comes up but isn't confirmed**, add it under **Proposed**. Never mark something Decided unless the user has clearly agreed to it; if unsure, ask.
- **When a decision changes or reverses an earlier one**, edit or remove the old entry so the doc never contradicts itself.
- **When an open question is answered**, tick or remove it in *Open questions and next steps*, and record the answer in the relevant section.
- **New topics** get their own `##` section following the existing pattern: a short intro paragraph, then **Decided** and **Proposed** lists.
- Update the `Last updated` date at the top whenever the doc changes.
- Match the doc's existing voice: plain, short sentences, no marketing language.
- After editing, tell the user briefly what changed in the doc.

Technical decisions (backend language, networking, Unity version, packages) are recorded in the architecture doc. The design doc's *Technology* section stays a short player-facing summary and links there; keep the two consistent.

## Keeping the architecture doc current

Update [docs/architecture.md](docs/architecture.md) whenever the structure or technology changes: a new top-level folder, project, assembly, service, package, protocol or external dependency, or an answer to one of its open decisions. Mark anything not yet agreed as **Proposed**, the same as the design doc.

## Working conventions

- The server is authoritative. Gameplay rules and simulation (power, water, economy, mail, rent, votes, robot programs) belong on the server, not in Unity MonoBehaviours. The client renders state and sends player intents.
- Build the smallest end-to-end slice first, as the design doc says ("Prototype first"), before broadening a system.
- Unity work: never hand-edit or delete `.meta` files on their own; keep them in step with their assets. Scenes, prefabs and project settings are best changed in the Unity Editor, so say when a step needs the user to do something in the Editor.
- Commit only when asked. When asked to commit and push, commit directly to `main` and push to `origin main`; no feature branches or pull requests for now (single developer).
- Keep [README.md](README.md) in step with the project's status, technology and layout.
