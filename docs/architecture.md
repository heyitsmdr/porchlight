# Porchlight — Architecture

Last updated: 2026-12-06

> This file describes how the repository and the running game are put together. Gameplay design lives in [game-design.md](game-design.md). Items marked **Proposed** are not yet agreed.

## Current state

Four slices work end to end. The first is planting tomatoes that grow on the server. The second is a street of neighbors: each player signs in with a development identity, gets their own plot and house on one street, and sees the other players walk around, with porch lights on for whoever is online. The third is a money loop: coins, a wallet journal, an inventory of containers and item stacks, an NPC produce stand, and rent. The fourth is mail: letters with attached items between houses on the street, and letters from the town. A Go server ticks one neighborhood and saves it to SQLite, so plots, crops and positions survive a restart. The neighborhood is laid out on a map made as a Unity scene (Elm Street), whose gameplay data the server reads from `maps/`. The Unity client connects over WebSocket, loads that map scene, builds the plots on it from placeholder shapes and the first real models built in Blender (mailbox, porch lantern, street lamp), and sends intents. A client-side style test switches between day, dusk and night. Crops keep growing while the client is closed or the server is down.

```
Porchlight/
├── CLAUDE.md              Instructions for working on the repo with Claude
├── README.md              Project overview
├── .mcp.json              Unity MCP server config for Claude Code
├── .gitignore             Ignores Unity's generated folders and IDE files
├── .gitattributes         Line endings, Unity YAML merge, Git LFS rules
├── .github/workflows/nightly.yml  Nightly Windows build, uploaded to a Steam branch
├── client/                Unity project (Assets/, Packages/, ProjectSettings/)
│   └── Assets/
│       ├── Plugins/Google.Protobuf/   Protobuf runtime DLL from NuGet
│       └── Porchlight/                Project-authored assets, one assembly (Porchlight.Client)
│           ├── Art/Resources/         Models exported from art/ (Models/*.fbx) and Palette.png
│           ├── Art/Materials/         Palette.mat (models in scenes) and flat ground materials
│           ├── Audio/Resources/       Music (Music/TitleTheme.wav, made with Suno), streamed as Vorbis
│           ├── Editor/                Editor-only assembly (Porchlight.Editor): the map exporter
│           ├── Generated/             C# generated from proto/; do not edit
│           ├── Scenes/Boot.unity      Starts the game; GameBootstrap builds the player, UI and views
│           ├── Scenes/ElmStreet.unity The first neighborhood map
│           ├── UI/Resources/UI/       UI Toolkit theme (.tss) and stylesheet (.uss)
│           └── Scripts/               Networking/, World/, Maps/, Controls/, Economy/, Mail/, Menu/, UI/, DevTools/, bootstrap and HUD
├── server/                Go module github.com/heyitsmdr/porchlight/server
│   ├── cmd/neighborhood/  Local development server: one neighborhood, saved to SQLite
│   ├── cmd/devbot/        A scripted neighbor for testing with one client
│   └── internal/
│       ├── auth/          Signs players in from the credential in Join
│       ├── gateway/       WebSocket endpoint, one Protobuf message per WebSocket message
│       ├── maps/          Loads and checks map files exported from the neighborhood scenes
│       ├── pb/            Go generated from proto/; do not edit
│       ├── sim/           Plots, crops, residents, items, wallets, shops, rent, mail and the tick loop
│       └── store/         SQL storage: accounts, neighborhood snapshots, holdings, wallet journal, mail, migrations
├── proto/porchlight/v1/   The client/server message schema
├── maps/                  Neighborhood maps exported from Unity (<Scene>.json), read by the server
├── art/                   Blender model scripts, .blend sources and previews; see art/README.md
│   └── brand/             Logo, icon and banner SVGs, render.py, and the PNGs and favicon.ico in export/
├── tools/gen-proto.ps1    Regenerates pb/ and Generated/ from proto/
├── tools/build-art.ps1    Builds models in Blender and exports them into client/
├── videos/               Video recordings (.mp4), stored in Git LFS
└── docs/
    ├── game-design.md     Game design, source of truth for gameplay
    └── architecture.md    This file
```

How the slice works:

- **Main menu** (client, `Menu/`): `GameBootstrap` makes the UI and the time-of-day look first, then shows `MainMenu` over `PorchScene`, a porch built in code from placeholder shapes and the lantern and mailbox models, set at night. `LanternFlicker` makes the lantern's occasional stutter and synthesizes its buzz as an `AudioClip` at runtime, so it has no audio asset. `MainMenu` loops `Music/TitleTheme` quietly, fading it in over a few seconds and out with the menu. Nothing connects until Enter: the menu fades out, the porch is destroyed, the camera is put back, and `GameBootstrap.StartGame` builds the rest. `-skip-menu` on the command line goes straight into the game, for extra test clients.
- The client connects to `ws://127.0.0.1:7777/ws` and sends `Join` with a name and a credential. The `auth` package checks the credential and returns the player's account. The neighborhood then gives a new player the first vacant plot and replies with `Welcome`: the map's name and version, the street names, every plot with its address and state, the walkable area, who is online, and the server clock. A full neighborhood replies with an `Error`.
- **Identity, for now:** the client makes a random development token once per profile and keeps it in PlayerPrefs. The first `Join` with a new token creates an account. The server stores only a SHA-256 hash of the token. One session per player: signing in again replaces the old session. `Join.credential` is a `oneof`, so password and Steam sign-in can be added as new cases.
- Player actions are intents (`PlantSeed`, `Harvest`, `TillSoil`, `RemoveSoil`, `Move`). The server applies its rules and broadcasts the result (`TileUpdate`, `PlayerMoved`), or replies with an `Error`. Planting, harvesting and tilling only work on the player's own plot. The client changes nothing until the server answers, apart from its own character's movement.
- **Movement:** the client moves its own character at once and sends `Move` up to 10 times a second. The server clamps moves to the walkable area and enforces a speed limit with a small allowance, so uneven network timing isn't punished. A refused move comes back to the sender as a `PlayerMoved` with their own ID, and the client snaps back. Other clients smooth remote characters towards the reported positions.
- **Presence:** `PlayerJoined` and `PlayerLeft` tell everyone who is online. Each house's porch light is on while its owner is online.
- **Maps:** a neighborhood's layout comes from its map, a Unity scene. See *Neighborhood maps* below.
- A crop's stage is worked out from its planting time and the clock, so it grows the same whether or not anyone is connected. Each tick, the server broadcasts tiles whose stage changed.
- The client smooths crop size between stages using the server's planting and ripening times, but never shows a crop as ripe before the server says so.
- The neighborhood's state is owned by a single goroutine. Connections talk to it through channels, and a client that falls behind is dropped and can reconnect.
- **Inventory** (`sim/items.go`): the item catalog is fixed in Go for now. Each item type has a weight per unit, in whole grams, and a container's kind sets its capacity in grams. Every stack is an `Item` with its own ID, a type, a quantity and a container. Each resident has a backpack (30 lb) and house storage (500 lb); the catalog writes these with `pounds()` and `ounces()` helpers that round to grams. `MoveItem` moves a whole stack, splits part of one off (also within the same container), or merges into a matching stack. `StackAll` merges every stack of a type in a container. Harvests and purchases top up the oldest matching stack in the backpack. Planting takes a seed from the backpack, and a harvest is refused while the backpack is full, so the crop keeps growing. House storage can only be used within reach of the player's own door. The server checks this using its own copy of the player's position. Items and containers share one ID sequence, so containers can later become items.
- **Wallet** (`sim/wallet.go`): coins are whole numbers. Every change goes through one function that refuses overdrafts, appends a `JournalEntry` (time, kind, amount, balance after, description, counterparty, and item, quantity and unit price for trades), and sends the owner a `WalletUpdate`. Entries are never changed. The client pages back through the journal with `GetWalletJournal`, newest first. Entries not yet saved come from memory, and older ones are read from SQLite off the simulation goroutine. The result is handed back to the simulation goroutine through a `calls` channel before it is sent.
- **Shops** (`sim/shop.go`): the produce stand is an NPC shop past the east end of the street, with unlimited stock and coins. The walkable area extends to include it. Buying and selling need the player within the shop's reach, and trade only with the backpack.
- **Rent:** each resident's rent comes due every `-rent-every` and is checked on every tick, whether or not the player is online. Rent pays what it can and records the rest as owed. Owed rent is collected after the player's next sale, and the player gets a letter from the town hall about it, at most one while an unread one is waiting. Rent goes to the neighborhood's treasury. After a long outage, only one period is charged. New residents get 50 coins and 5 seeds, recorded as a journal entry.
- **Mail** (`sim/mail.go`): a `Letter` has a sender, a recipient, a body of up to 500 characters, up to 4 attached stacks, a sent time and a delivery time. `SendMail` addresses a house number on the street and needs the sender at their own front door. Attached items leave the backpack at once and travel as a type and quantity, not as `Item`s; `TakeLetterItems` turns them back into items in the recipient's backpack, again only at the door and only if all of them fit. Each tick delivers letters whose time has come (`-mail`, default 1 minute) and sends the recipient a `MailUpdate` with `arrived` set. `OpenLetter` marks a letter read from anywhere, and `DeleteLetter` is refused while items are still attached. A mailbox holds 50 letters, counting those on the way; town letters (welcome, rent due) skip that limit and arrive at once. Delivered letters come in `Welcome.mail`. Letters share the item ID sequence. A letter whose delivery time passed while the server was down is simply in the mailbox when it starts. The server also decides how each mailbox looks to the whole street. `Plot.mail_flag_up` is set while the owner has an unread delivered letter. `Plot.mailbox_open` is set while the owner is online, has told the server their mail window is open (`UseMailbox`), and stands within reach of the mailbox. Both are worked out again after every intent from the owner, each delivery and each sign-out, and a `PlotUpdate` goes out only when one changes. They aren't saved; `Restore` works them out from the mail.
- **Pointing at things** (client, `Controls/WorldInteraction.cs`): one component reads the pointer for the whole world. It raycasts under the cursor. A soil tile gets highlighted and its actions are sent as intents (plant, harvest, remove soil). Bare ground on a plot shows a cursor on its cell: on your own plot, double-click or Till soil puts soil there, and the menu says when the house or the front walk is in the way. Any object with an `Interactable` component (`World/Interactable.cs`) supplies its own double-click action and right-click menu rows, and shows its own hover effect (brighter, with a gentle swell). `Interactable` fits a box collider around the object's renderers if it has none. The player's own mailbox is the first one: `MailWindow` makes it interactable and tells the server, through `Mailbox.SetInUse`, while the mail window is open. It sends only changes, and sends again after a reconnect. Every house's flag and door, the player's own included, come from the server's `Plot` fields, applied in `PlotView`.
- **Persistence:** when state has changed, the neighborhood copies it into a snapshot every 10 seconds (`-save`) and hands it to a saver goroutine, so the tick loop never waits on the database. It saves once more on shutdown. Each save is one transaction. It replaces the neighborhood's plots, crops, resident positions, wallets, containers, items and letters, and appends new wallet journal entries. Balances and journal entries are always saved together, so they can't disagree. Journal inserts ignore entries already saved, so the saver can resend entries it hasn't confirmed yet. Accounts are written straight away when created. A failed save is retried at the next interval. A crash loses at most the last interval.

### Nightly builds

`.github/workflows/nightly.yml` builds the Windows client every night at 09:17 UTC (off the hour, since GitHub drops scheduled runs on the hour under load) and uploads it to a Steam branch. It can also be run by hand from the Actions tab, with or without the upload.

- **Skipping:** a scheduled run builds only if `main` has changed since the last successful nightly. A failed run is retried the next night.
- **Build:** GameCI's `unity-builder` runs Unity in batch mode inside GameCI's Docker image for the version in `ProjectVersion.txt`, on a GitHub-hosted Linux runner. It builds the scenes enabled in Build Settings as `Porchlight.exe`, with the Mono scripting backend (IL2CPP for Windows would need a Windows runner). Only the client's LFS files are pulled, so art sources and videos don't use LFS bandwidth. Unity's `Library/` is cached between runs. The build is kept as a workflow artifact for 3 days.
- **Upload:** Valve's `steamcmd`, downloaded from Valve on each run, signs in as a build account and runs an app build script written by the workflow. It uploads the whole build to one Windows depot and sets it live on the `nightly` branch, never the default branch. Steam credentials only pass through Valve's tool, not a third-party action. The saved sign-in is deleted at the end of the job.
- **Settings**, under the repository's Settings > Secrets and variables > Actions:
  - Secrets: `UNITY_EMAIL`, `UNITY_PASSWORD`, and either `UNITY_LICENSE` (the contents of a Personal license file, `C:\ProgramData\Unity\Unity_lic.ulf`; Unity Hub only writes it after Preferences > Licenses > Add > Get a free personal license, even if a license is already listed, because newer installs otherwise keep only `%LOCALAPPDATA%\Unity\licenses\UnityEntitlementLicense.xml`, which GameCI can't use) or `UNITY_SERIAL` (Pro). `STEAM_USERNAME` and `STEAM_CONFIG_VDF`.
  - Variables: `STEAM_APP_ID`, `STEAM_DEPOT_ID`, and optionally `STEAM_BRANCH` (default `nightly`). Until `STEAM_APP_ID` is set, the workflow builds but doesn't upload.
- **Steam sign-in:** the build account is a separate Steam account with only *Edit App Metadata* and *Publish App Changes To Steam* for this app, and Steam Guard by email. Sign in once with `steamcmd +login <name>` on a PC, enter the Steam Guard code, then store `config/config.vdf` from the steamcmd folder, base64-encoded, as `STEAM_CONFIG_VDF`. If a nightly fails asking for a Steam Guard code, the saved sign-in has expired: sign in again and replace the secret.
- **Server address:** builds still connect to `ws://127.0.0.1:7777/ws`, so a Steam build needs a local server until one is hosted.

### Dev bot

`server/cmd/devbot` is a scripted neighbor for testing with only one Unity client. Run it with `go run ./cmd/devbot -name Robin`.

- It is a separate client process, not part of the server. It connects over the same WebSocket, signs in with a development token made from its name, and gets the same `Welcome` as the Unity client. Each name is its own player, and the server gives it the next vacant plot.
- Its behavior lives entirely in the bot. Every 100 ms it sends a `Move` that walks it up and down in front of its house. Every 2 seconds it plants empty tiles in a checkerboard (while it has seeds) and harvests ripe ones. With 8 tomatoes, or no seeds left, it walks to the produce stand, sells its tomatoes, buys up to 10 seeds while keeping 20 coins for rent, and walks home.
- The server treats it exactly like a player. Its moves go through the same speed and bounds checks, and it can only plant on its own plot.
- It is not an NPC. The design's NPCs (townsfolk, fallback utility operators) will run inside the server's simulation. The bot only stands in for a second person at a keyboard.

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
- **Schema format:** Protocol Buffers (proto3). `protoc` generates C# for Unity and Go for the server. The Go side uses `google.golang.org/protobuf`; Unity uses the `Google.Protobuf` DLL from NuGet, kept in `client/Assets/Plugins/`.
- **Transport:** WebSocket, with one binary Protobuf message per WebSocket message. It is easy to debug, works in both Go and Unity without extra engines, and is fast enough for a slow-ticking simulation. The Go server uses `github.com/coder/websocket`; the client uses .NET's built-in `ClientWebSocket`. UDP or raw TCP can be revisited if it ever falls short.
- **Storage, for now:** SQLite, through Go's `database/sql` and the pure-Go `modernc.org/sqlite` driver, so no C compiler is needed. All storage code is in `server/internal/store`. Its SQL sticks to what SQLite and PostgreSQL share (`ON CONFLICT` upserts, portable column types), so moving to Postgres means a new driver and switching `?` placeholders to `$1`. Schema changes are numbered migrations in `store.go`, recorded in a `schema_migrations` table. Migrations that have shipped are never edited.
- **Sign-in, for now:** development tokens only, as described in *Current state*. They are for local development and must not be offered on a public server.
- **Art pipeline:** models are made in Blender, driven by Python scripts in `art/blender/` that run headless through `tools/build-art.ps1`. Scripts, `.blend` files and previews all live in the repo (binaries in Git LFS), so models can be rebuilt when the art direction changes. Each model is owned either by its script, which rebuilds its `.blend`, or by its hand-made `.blend`. Models are exported as FBX into `client/Assets/Porchlight/Art/Resources/`. The pipeline was first built with Blender 5.3. Details are in `art/README.md`.
- **Builds and distribution:** a nightly GitHub Actions workflow builds the Windows client with GameCI's `unity-builder` and uploads it to a private Steam branch with Valve's `steamcmd`. Actions are pinned to commit SHAs. See *Nightly builds*.
- **Brand images (Proposed):** the icon, logo and banner are hand-written SVGs in `art/brand/`. `python art/brand/render.py` draws each one at its target size in headless Edge or Chrome and writes PNGs and a multi-size `favicon.ico` to `art/brand/export/`, with no other dependencies. The exported PNGs are committed so the README and store pages can use them. The game's window icon is not set yet; it goes in the Unity Player Settings.

**Proposed**

- **Input:** Unity Input System package (installed by the template), using its Tap and Hold interactions to separate right-click menus from camera drags.
- **Glance mode:** Run In Background enabled, a lowered frame rate, and a few Windows API calls to keep the window on top.
- **Storage later:** PostgreSQL, once there is more than one server process or hosting needs it.
- **Sign-in later:** username and password, Steam (Steamworks session tickets), or both, as new cases of `Join.credential` in the `auth` package.
- **Holdings ownership:** wallets and inventories belong to players, but for now the neighborhood a player lives in owns them at runtime and saves them. Once players can move between neighborhoods or mail items across the game, they need a home outside any one neighborhood, such as a player service. Mail lives in the recipient's neighborhood for now, and attachments are stored as type and quantity; once items carry quality or a maker's mark, attachments need to keep the items themselves. Item and journal IDs come from per-database counters, which also needs revisiting with more than one server process.
- **Model colour:** every model is coloured from one palette texture (`Palette.png`, generated from `art/blender/lib/palette.py`), so all models share one URP Lit material, which the client creates at runtime. Each swatch is a 32 px vertical gradient (light top, dark bottom) and models pick a point on it per vertex by height, which gives the soft painted shading of Two Point Museum without per-model textures. The texture is bilinear-filtered; U sits mid-column and V stays 4 px inside each swatch, so filtering doesn't reach a neighbour until the smaller mip levels. This fits a flat-shaded low-poly style. The art direction now targets Two Point Museum, whose surfaces carry soft gradients and simple painted detail, so some models (characters and hero props first) will likely need their own textures and materials alongside the shared palette.
- **Hand-made and outsourced models:** models made by hand in Blender or by a freelance artist come in through the `"hand"` mode in `art/README.md`, whose export is not wired up yet. AI-generated meshes (Tripo and similar) are for concepts only: their dense, messy topology and baked textures don't suit rigging, the modular grid or a consistent style.
- **Character appearance:** the character model (`art/blender/models/character.py`, exported as `Character.fbx`) holds every part as its own object, named `<Slot>_<Style>` (`Hair_Bob`, `Top_Tee`), all sharing an origin at the feet. `World/CharacterView.cs` shows it in the game, for the local player and other residents, with one part per slot (`Wear`); everyone wears the default look for now, and a capsule stands in if the model isn't built. Recolourable parts are painted with the palette's character tints (`palette.TINTS`: skin, hair, top, top accent, bottom, shoes), and each character gets its own small copy of the palette texture (256x256) with those swatches replaced, so all characters keep one mesh per part and one shader. An appearance is then a handful of part names and six colours, small enough to go in `Player`. The default character is about 4,000 triangles. It is static for now; animation (a skinned rig exported with the FBX, or rigid parts moved in code) is still to decide.
- **Night lighting:** the PC renderer already uses URP's Forward+ rendering path, so a street full of porch lights, windows and street lamps isn't capped by URP Forward's per-object light limit. Light sources glow through emissive palette swatches (`PaletteEmission.png`, set per renderer with `Art.SetGlow`) and URP bloom. Point lights cast no shadows. Distant or small lights can be emissive only, with no real light, to keep the light count down with 50 households in view.
- **Time of day (style test):** `World/TimeOfDay.cs` sets the sun or moon, a plain sky colour that matches the fog, trilight ambient, fog and post-processing (Neutral tonemapping, bloom, colour adjustments, vignette) for day, dusk and night, and blends between them. It publishes `TimeOfDay.Darkness` (0 to 1), which `LampLight` (porch lanterns, street lamps) and house windows read. The post-processing volume and camera settings are made in code, like the rest of the world, so `Porchlight.Client` now references URP's runtime assemblies. T steps through the phases for now, and the console's `time` command sets a phase or a clock hour, blending through dawn, day, dusk and night. Later the server's world clock drives it, so every player sees the same time. Materials made at runtime with the emission keyword may lose that shader variant in a player build; real material assets, or a shader variant collection, fix that before shipping.
- **Admin console:** `DevTools/DevConsole.cs` is a pull-down IMGUI console, opened with the backquote key (`), with a small command registry (`DevConsole.Register`), history and tab completion. Commands live in `DevTools/AdminCommands.cs`. The first, `time`, forces the time of day for lighting tests. Console commands only change what one client shows. Commands that change the world (coins, rent, mail, weather) become requests the server checks against an admin role, not client-side changes. The console is in every build for now, including the nightly Steam build; gate it to development builds or admin accounts before players get access.
- **UI scale:** the placeholder IMGUI windows draw through one scale, set with `Hud.BeginGUI()` at the start of every `OnGUI`, and lay out against `Hud.Width` and `Hud.Height` instead of `Screen`. Code in `Update` turns the Input System's pointer into UI units with `Hud.ToGui`; IMGUI's `Event.current.mousePosition` is only fresh during mouse events, so it is unreliable outside them. The right-click menu is a `GUI.Window`, like the other windows, so IMGUI's window handling can't put a closed or unfocused window's input ahead of it. The scale is automatic (1 at 1080p, rising in quarter steps with the window's height, 2 at 4K) or set with the console's `uiscale` command, which saves it in PlayerPrefs. Windows are kept on screen when the scale grows. IMGUI scales its text as an image, so very large scales may look soft; the real UI should handle scaling itself (UI Toolkit's panel scale, for example).
- **Units:** the protocol carries exact metric integers (`ItemType.weight_g`, `Container.capacity_g`; the old millilitre fields are reserved) and `Units.cs` in the client formats them in US customary units for display (`Units.Weight`). New size types follow the same split. See *Units* in the design doc.
- **Game UI:** the placeholder IMGUI windows move to UI Toolkit one by one; mail and inventory are done. See *User interface* in the design doc.
  - `UI/UiRoot.cs` builds one runtime panel in code, like the rest of the client: `PanelSettings` made at runtime, the theme `UI/Resources/UI/PorchlightTheme.tss` (Unity's default runtime theme, so built-in controls such as text fields and scroll views work) and the stylesheet `UI/Resources/UI/Porchlight.uss`, loaded through `Resources`. The panel has three layers (HUD, windows, overlays) and follows `Hud.Scale`, so `uiscale` scales it too.
  - `Porchlight.uss` holds the theme tokens as USS variables (surfaces, the bottom edge colour, text colours, meaning colours, corner radii) and the shared components (window shell, buttons, chips, tags, fields, rows, scrollbars, HUD pills), scoped under `.pl-root` so they win over the default theme's single-class rules. The style is "Toybox" (see *User interface* in the design doc): white panels with a solid darker bottom edge for depth, since UI Toolkit has no drop shadows. Each system has a colour class, `pl-sys--<id>` (inventory, mail, wallet, shop, character), which sets `--pl-sys`, `--pl-sys-dark`, `--pl-sys-soft` and `--pl-sys-ink`; a window gets its class from `WindowSpec.Theme` (default: its id) and a rail button from `RailEntry.Theme`, and everything inside follows through the inherited variables. Colours are opaque: the project renders in linear colour space, where UI Toolkit blends alpha in linear light, so translucent fills look much stronger or more washed out than intended.
  - `UI/Window.cs` is the window shell: a header in the window's system colour with an optional icon (`WindowSpec.Icon`), title, context text, header buttons, collapse and close, and a `Content` element the feature fills. Opening and closing animate with USS transitions (`.pl-window` and `.pl-window--hidden`): `Window.SetOpen` lays the window out in the hidden pose, removes the class to pop it in, and on close waits for the closing transition before hiding it. `UI/WindowManager.cs` registers windows from a `WindowSpec` (id, title, hotkey, default position and size) and owns opening, closing, focus and z-order, hotkeys, keeping windows on screen, and saving each window's position in PlayerPrefs. Features never touch it beyond `Register`, `Open`, `Close` and `Toggle`. `LeftInset` keeps windows clear of the rail.
  - UI Toolkit gets input through an `EventSystem` with the Input System's `InputSystemUIInputModule`, which `UiRoot` creates if the scene has none; `Porchlight.Client` references `UnityEngine.UI` for it. `PointerGestures.OverUi` tells the world to ignore clicks, right-clicks and scrolling over a window, and `Hud.Typing` includes a focused UI Toolkit text field. Escape leaves a text field.
  - `UI/UiSounds.cs` plays UI sounds. `UiRoot` attaches it to the panel root, where one trickle-down `PointerEnterEvent` handler plays a soft hover tick for any enabled `Button`, rate-limited so sweeping across a row stays quiet. The tick is synthesized at startup, so there is no audio asset for it.
  - `Economy/InventoryWindow.cs` lists containers in three groups: Carried (the backpack), Nearby (containers the player can reach now) and Elsewhere (shown but read-only). The grouping uses `Holdings.CanReach`, the client's copy of the server's reach rule; the server still checks every move. The item table has search, sorting by name, quantity and weight, an amount field (digits only), Stack all, Split and Sell (backpack, at a shop). Dragging a row onto a container moves it there; onto a stack of the same type merges it. A shed or other storage needs containers with a location on the server, and `CanReach` checking distance to that location, before it can appear under Nearby.
  - `HudView.cs` builds the pieces always on screen in the HUD layer: the rail, the address and street top left, time, coins and rent top right (white pills, each with a round coloured icon), a connection line, toasts for server notices, errors and new mail, and a controls hint. It replaced the IMGUI `StatusOverlay`. `UI/Rail.cs` is the launcher, a white tab attached to the left edge of the screen with one round button per window in that window's system colour; its hover label sits beside it in the HUD layer: features add a `RailEntry` (label, icon, hotkey, open state, toggle, badge), or `Rail.For(window, icon)` for a window on the shared shell. `UI/Icon.cs` draws line icons with `Painter2D` from a small subset of SVG path data on a 24-unit grid, in the element's text colour, so no image assets are needed.
  - Snapping, resizing and the other windows (wallet, shop, context menu) come next. Fonts live in `UI/Fonts/` (outside `Resources`, so only what the stylesheet references ships): Baloo 2 ExtraBold and Nunito SemiBold and ExtraBold, static Latin-subset TTFs from Fontsource (repackaged Google Fonts), with their SIL Open Font License files beside them. Each has a dynamic TextCore font asset (`* SDF.asset`) that `Porchlight.uss` points to with `-unity-font-definition`. The assets are prefilled with ASCII, Latin-1 and the punctuation the UI uses (– — ‘ ’ “ ” … •), so Play mode doesn't add glyphs and rewrite them; that makes each about 4 MB. Unity 6.6's Advanced Text Generator doesn't render static font assets, so they stay dynamic. Nunito SemiBold's weight table maps bold (700) to Nunito ExtraBold, so `-unity-font-style: bold` uses the real weight; Baloo rules don't ask for bold. Supporting other scripts later needs fuller font files or fallback font assets.
- **Street lamps:** placed in the map scene, lit by `LampProp`. Once the power grid exists, they belong to the town and the server owns them.
- **Loading models:** the client loads the models it builds at run time (houses' lanterns and mailboxes) from a `Resources` folder through `Art.Spawn`. Models placed in map scenes are ordinary prefab instances of the FBX, which import with `Art/Materials/Palette.mat` so they look right in the Editor; at run time `Art.UsePalette` gives them the shared runtime material. Move to Addressables once there are enough assets for load times or build size to matter.
- **Blender MCP:** a Blender MCP server, so Claude can work in a running Blender alongside the scripts. The likely choice is the community `blender-mcp` add-on, which needs review before it is installed.
- **Robot programs:** the server parses, validates and runs robot programs. The client sends a program as blocks or text and gets back the parsed rules or errors, so the scripting language is implemented once, in Go. Blocks and rules travel in the shared schema format.

## Neighborhood maps

Each kind of neighborhood is a map: a Unity scene made in the Editor. Many neighborhoods can use one map. The first is `Scenes/ElmStreet.unity`, laid out like the street the server used to generate.

- **In the scene:** a `NeighborhoodMap` component (its street IDs and the names new neighborhoods give them, and the walkable area), a `PlotMarker` for every plot, `ShopMarker`s, `StreetSign`s and scenery: ground, streets, lamps (`LampProp`), each plot's lawn and path. The scene's name is the map's name. Components live in `Scripts/Maps/`.
- **Plot markers:** a marker's address (street ID and house number) is what ties it to the plot saved on the server. Its origin is the middle of the house's front wall and its +Z points out the front door. It sets the biggest house size class the plot allows (`maxHouse`: S, M, L or XL; XL is a mansion), the lot's grid in 1 m cells (`lotSize`, with an even width), the front yard in rows (`frontYard`) and the soil bed a new plot starts with (`startingSoil`), and draws all of it as a gizmo: the cell grid, the biggest house allowed with the small starting house inside it, the front walk and the starting soil. Cell x runs from the house's left as you look out of its front door (the marker's -X), cell y from the street back. The house's front wall is `frontYard` rows back, centred, and the front walk is the two middle columns of the front yard; nothing can be placed there. The classes and their footprints in cells are in `Scripts/Maps/HouseSize.cs` and `maps.HouseSize.Footprint` (S 4 × 3, M 6 × 4, L 8 × 5, XL 12 × 7; widths are even so houses centre on the grid). Elm Street's plots are 12 × 14 cells with a 2-row front yard and an 8 × 6 starting bed one row behind the biggest house. The door spot (where the owner appears and uses their mailbox and storage) is halfway down the front yard; the mailbox stands beside the path. Scenery that belongs to the plot sits under the marker and moves with it.
- **Export:** saving a map scene runs `Editor/MapExporter.cs`, which checks the map (addresses unique and on known streets, walkable area not empty, the biggest house and the starting soil on the lot, and the soil clear of the house and the walk) and writes `maps/<Scene>.json`: the walkable area, streets, each plot's address, door and mailbox spots, grid size, front yard, starting soil and biggest house class, and shops. The file is format 3. Porchlight > Export Neighborhood Maps does the same. The file is sorted and rounded to the millimetre so it only changes when the map does; it is committed with the scene. `maps/*.json` is kept with LF line endings.
- **Server:** `internal/maps` loads and validates the file, and hashes it (with LF line endings) as the map's version. The `-maps` flag names the folder (default `../maps`) and `-map` the map for a new neighborhood (default `ElmStreet`). A saved neighborhood keeps the map it was created on, in `neighborhoods.map`. Street names are per neighborhood, in the `streets` table, starting from the map's defaults. Plots are saved with their street, house number and house size class (`plots.house_size`, default `S`). A plot on the server is its whole grid of cells (`sim.Plot.Tiles`); soil is saved per cell in the `soil` table and crops by cell in `crops`. `plots.grid` is 0 for plots saved before the grid, which had only a garden: on load the garden becomes the map's starting soil bed and its crops move onto the grid with it, and the next save marks them 1. A new plot gets the map's starting bed. `TillSoil` puts soil on a free cell of the player's own plot (free for now, a stand-in until things are placed by a placement system) and `RemoveSoil` takes bare soil off; planting needs soil. Both broadcast a `TileUpdate` whose `soil` flag says whether the cell has soil. A `Plot` message lists only its soil cells, plus `front_yard`, so the client can work out the house's cells and the walk the same way the server does. On load each saved plot finds its marker by address, so a plot can move in the scene without losing anything. A saved address the map no longer has stops the server with an error, so nobody loses their home to a map edit; addresses the map gained are added as vacant plots; soil or crops a map edit leaves under the house, on the front walk or off the lot are dropped with a warning; a house bigger than its plot now allows also stops the server. `maps.HouseSize` holds the classes; changing a house's size goes through `setHouseSize`, which refuses a size past the plot's cap or one whose cells have soil on them, and tells everyone (nothing in play calls it yet). The produce stand stands where the map's `produce-stand` shop marker is; the server still decides what it trades.
- **Client:** `Scenes/Boot.unity` signs in. On `Welcome`, `NeighborhoodView` loads the named map scene additively (it must be in Build Settings), finds each plot's marker by address and builds the house (at the size class the server sends in `Plot.house_size`, rebuilt if it changes), a soil tile on each cell with soil (added and removed as `TileUpdate`s arrive), an invisible ground collider over the lot (`PlotGround`) with a cursor for the cell under the pointer, and the label (address, owner and "Houses up to M", from `Plot.max_house_size`) under it, then replays any updates that arrived while loading. It writes the neighborhood's street names onto `StreetSign`s. It also rebuilds the map file from the loaded scene and warns if its hash differs from `Welcome.map_version`, which means the scene and the server's file disagree. The server still sends each plot's door spot, which `Holdings` uses for its storage reach.
- **Mail** addresses a house number and a street ID; zero means the sender's own street.
- **Proposed:** the server finds a neighborhood of the kind a new player picks, across neighborhood servers; maps hold up to 50 plots, with plots expansion hasn't opened shown as empty lots; walkable areas grow from one rectangle into shapes with obstacles; per-map lighting and post-processing come from the map scene instead of `TimeOfDay` alone; map scenes load through Addressables once there are several. The server checks a plot's house size class before a player moves into a plot, once players can move.

## Repository layout

**Proposed.** Most of this is now in place; see *Current state* for what exists.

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
- The template's sample content (`Scenes/`, `Settings/`, `TutorialInfo/`) stays where Unity put it for now.
- The slice uses a single assembly, `Porchlight.Client`. Split it per area once there is enough code for compile times to matter.

## Open technical decisions

- [x] Unity version and render pipeline: Unity 6.6, moving to 6.7 LTS when it ships, with URP.
- [ ] Upgrade the client to Unity 6.7 LTS once it is released.
- [x] Client/server transport and schema format: WebSocket carrying Protobuf messages.
- [ ] How clients find the server hosting their neighborhood, and how neighborhoods move between machines.
- [x] Persistent storage for world state: SQLite for now, snapshotting every 10 seconds while state changes and on shutdown. PostgreSQL is the likely next step.
- [ ] When to move from SQLite to PostgreSQL.
- [ ] Authentication and accounts: development tokens for now. Username/password, Steam, or both, and whether accounts live in a shared service.
- [ ] The scripting language and sandbox for garden robot programs.
- [ ] Hosting and deployment for neighborhood servers.
- [x] How client builds reach testers: a nightly GitHub Actions build, uploaded to a Steam branch.
- [ ] Steamworks SDK integration in the client (Steam sign-in, overlay), and whether to build with IL2CPP before release.
- [ ] How models are loaded long term: `Resources` for now, Addressables later.
- [ ] Exporting hand-made `.blend` models (`OWNER = "hand"`) through the same build.
