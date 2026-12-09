<p align="center"><img src="art/brand/export/banner@2x.png" alt="Porchlight: a lit lantern over a street at dusk" width="920"></p>

# Porchlight

An online life game for PC, played from an overhead camera. Players live in neighborhoods of up to 50 households. On the surface it is cozy: gardening, mail and trading with neighbors. Underneath, power, water, production chains and elected governments are intertwined systems that open up as players get curious.

The game can be played actively, or passively in a small glance window on a second monitor. The world keeps running while you're away.

## Status

Prototype. A Go server simulates one neighborhood: a street of plots with houses, laid out on Elm Street, the first neighborhood map, made as a Unity scene: four streets with 28 plots, trees, wildflowers, street lamps and signs, and a post office anyone can walk into. Each house has a nameplate with its address and owner. Each player signs in with Steam (or a development identity without Steam) and gets their own plot, named after their Steam display name, a bare grid of 1 m cells where they can place garden boxes wherever there's room, then plant and harvest tomatoes that grow in real time on the server. Neighbors see each other walk around, and a house's porch light is on while its owner is online. Players can walk into their own house: the character goes inside, smoke rises from the chimney for the whole street to see, and a House window shows the house, its storage and a placeholder for changing your look. Signing out inside brings you back inside. A first money loop works: players start with coins, seeds and garden boxes, buy seeds and garden boxes and sell tomatoes at a produce stand, pay rent on a timer, and manage items in a backpack and house storage. Every coin in or out is recorded in a wallet journal. Neighbors can mail each other letters with items attached from the mailbox by their front door, and the town mails a welcome letter and rent warnings. State is saved to SQLite and survives restarts. The world mostly uses placeholder shapes. The starting house, mailbox, porch lantern and street lamp are the first models built with the Blender pipeline in `art/`, and a style test switches between day, dusk and night. A first customizable character model is built in Blender and used for every player. It stands, walks and jumps (Space), and neighbours see each other jump. The game opens on a main menu over a porch at night, with quiet lo-fi music.

## Technology

- **Client:** Unity 6.6 with URP, for PC (Windows first). It moves to Unity 6.7 LTS when that ships.
- **Server:** Go. The server owns the persistent world simulation and is the source of truth. The client renders state and sends player actions.
- **Storage:** SQLite for now, written so a move to PostgreSQL is small.
- **Protocol:** Protocol Buffers over WebSocket. The schema lives in `proto/`, and both sides' code is generated from it.
- **Builds:** a nightly GitHub Actions workflow builds the Windows client and uploads it to a private Steam branch, then deploys the server to a DigitalOcean droplet.
- **Art:** Blender, driven by Python scripts kept in `art/`, exporting FBX models into the Unity project.
- **Music:** made with [Suno](https://suno.com) and kept as WAV files in the Unity project (Git LFS).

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
├── server/          Go module: neighborhood server, simulation, storage, dev bot
├── proto/           Protobuf schema shared by client and server
├── maps/            Neighborhood maps exported from the Unity scenes, read by the server
├── art/             Blender model scripts, .blend sources, previews, and the logo in art/brand/
├── tools/           Code generation and art build scripts
├── .github/         Nightly workflow (Windows client to Steam, server to the droplet)
├── deploy/          Droplet setup and server deploy scripts
├── videos/          Video recordings, stored in Git LFS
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
   `-grow` sets how long a tomato takes to ripen (default 2 minutes). `-rent` and `-rent-every` set the plot fee and how often it is charged (default 20 coins every 10 minutes). `-mail` sets how long a letter takes to arrive (default 1 minute). State is saved to `server/porchlight.db`; delete it to start the street over. The neighborhood is laid out on a map from `maps/` (`-map`, default `ElmStreet`, used when the neighborhood is first created). Run with `-h` for other flags.
5. Open `client/` in Unity Hub with Unity 6.6 (6000.6.0f1), open `Assets/Porchlight/Scenes/Boot.unity` and press Play. Press Enter on the main menu to connect. The Editor and Development Builds connect to this local server; release builds, such as the Steam build, connect to the hosted server instead. It loads the neighborhood's map scene once the server says which one.

Controls: WASD to move, hold Shift to run, hold right mouse to turn the camera, scroll to zoom. Your plot is a grid of 1 m cells. Right-click a garden box for its actions, or double-click it to plant or harvest; right-click an empty box to pick it up back into your backpack (not while something is planted). Right-click a garden box in your backpack (I) and pick Place, then left-click cells on your plot to build boxes, or drag a garden box out of the inventory window and let go on your plot; right-click or Esc stops. Right-clicking bare ground on your plot also offers Place garden box. Boxes side by side join into one bed. They can go on any cell except under your house and on the front walk; more are sold at the produce stand. You can only plant on your own plot, and planting uses a seed from your backpack. Press I or Tab for the inventory, J for the wallet and M for mail, or use the coloured buttons on the rail at the left edge (mail shows a badge for unread letters). Your name and address are top left, neighbours and the produce stand have their names floating over them, and every lived-in house has its owner's name on a brass plaque on the front door; the time, your coins and the rent countdown are top right (click the coins for the wallet), and notices and errors pop up bottom right. Double-click your mailbox (or press M) to open your mail, or right-click it for Check Mail and Send Mail; it brightens under the pointer. Letters can be read anywhere, but sending and taking out attached items only work at your mailbox, by your front door, and its door drops open while you're there with the mail window open. The red flag on it is up while you have unread mail. Mail and inventory use the new UI Toolkit window shell: drag a window by its header and it opens where you left it. Windows and the HUD use the bright "Toybox" style, with each system in its own colour. Escape leaves a text field. The inventory lists your backpack, storage in reach and your other storage (greyed out); drag a stack onto a container to move it or onto a matching stack to merge, type an amount to move or split part of one, and use Stack all, search and the column headers to sort. Right-click any item, in the inventory or a garden box in the world, and pick Details for a window with a model you can turn by dragging (scroll zooms, double-click resets), its description and its properties. The other windows are still placeholder IMGUI. Press T to step through day, dusk and night (a style test for now), or open the console with the backquote key (`) and type `time 18:30`, `time dusk`, `uiscale 1.5` or `help`: windows glow where someone lives, porch lanterns are lit for whoever is online, and street lamps come on at dusk. Walk to the produce stand at the east end of the street to buy seeds and sell tomatoes. House storage only works while you stand at your front door. Houses, mailboxes, street lamps and the produce stand are solid, and your own front door swings open as you walk up to it. Keep walking into the open door to go inside: the House window opens (the house button on the rail brings it back while you're in), and Exit house or holding W, A, S or D walks you back out that way.

### Testing with more than one player

With Steam running, a client signs in with Steam and is named after your Steam display name. The server needs a Steam Web API publisher key in `STEAM_WEB_API_KEY` for that (see *Steam sign-in* in [docs/architecture.md](docs/architecture.md)). Without Steam, or with `-dev`, a client signs in with a development token kept in PlayerPrefs, one per profile. The Editor and a built player keep separate PlayerPrefs, so they are different development players. One PC only has one Steam account, so a second client on the same PC needs `-dev`.

- **A bot neighbor:** from `server/`, run `go run ./cmd/devbot -name Robin`. It moves into the next vacant house, walks up and down the street and keeps its garden planted. When it has a basket of tomatoes or runs out of seeds, it walks to the produce stand to trade. Each name is its own player.
- **Your name:** with Steam, it is your Steam name, shown with your avatar on the main menu. With a development identity, set it with `-name`.
- **More clients:** run a build with a development identity and a different profile, for example `Porchlight.exe -dev -profile sam -name Sam`. `-dev` also connects to the local server, `-local` does so while still signing in with Steam, `-server` points it at another address, and `-skip-menu` skips the main menu. In the Editor, the profile and name are fields on the `GameBootstrap` component.

### Editing a neighborhood map

Each kind of neighborhood is a scene in `client/Assets/Porchlight/Scenes/`, starting with `ElmStreet.unity`. Open it and change the scenery freely. Each plot is a `PlotMarker` with an address (street and house number); move or turn it as you like, keeping the room its gizmo outlines (the plot's cell grid, with the biggest house the plot allows, set by its house size class), but don't change an address once someone lives there. Saving the scene writes `maps/<Scene>.json` for the server; commit it with the scene and restart the server. A new map scene needs a `NeighborhoodMap` component and a place in Build Settings. Details are under *Neighborhood maps* in [docs/architecture.md](docs/architecture.md).

### Building models

Install [Blender](https://www.blender.org/) (5.3 or later), then run `tools/build-art.ps1` to rebuild every model, or `tools/build-art.ps1 mailbox` for one. See [art/README.md](art/README.md).

The logo, icon and banner are SVGs in `art/brand/`. After changing one, run `python art/brand/render.py` to re-export the PNGs and `favicon.ico`. It needs Edge or Chrome. If you change the icon, also copy the new PNGs into the Unity project for the game's window icon; see [art/README.md](art/README.md#the-game-icon).

### Nightly builds

`.github/workflows/nightly.yml` builds the Windows client every night when `main` has changed and uploads it to the `nightly` branch on Steam, then deploys the server to the DigitalOcean droplet. Setting up the droplet is in [deploy/README.md](deploy/README.md). Run it by hand from the Actions tab. The secrets and variables it needs are listed under *Nightly builds* in [docs/architecture.md](docs/architecture.md).

### Changing the protocol

Edit `proto/porchlight/v1/messages.proto`, then run `tools/gen-proto.ps1`. It needs `protoc` (`winget install Google.Protobuf`) and `protoc-gen-go` (`go install google.golang.org/protobuf/cmd/protoc-gen-go@latest`). Keep the Unity `Google.Protobuf` DLL version in step with `protoc`; see `client/Assets/Plugins/Google.Protobuf/README.md`.
