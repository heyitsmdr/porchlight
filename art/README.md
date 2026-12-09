# Art

Models for the Unity client, built with Blender.

```
art/
├── blender/
│   ├── build.py       Builds models without opening Blender's window
│   ├── lib/
│   │   ├── palette.py Every colour models may use, by name
│   │   └── kit.py     Shapes, the shared material, saving, export and previews
│   └── models/        One script per model (mailbox.py, ...)
├── source/            .blend files (Git LFS)
├── previews/          Rendered previews for review (Git LFS)
└── brand/             Logo, icon and banner (see below)
```

Exports go to `client/Assets/Porchlight/Art/Resources/`: `Models/<Name>.fbx` and the shared `Palette.png` and `PaletteEmission.png`. The client loads them with `Art.Spawn` (`Scripts/World/Art.cs`). Each FBX's `Palette` material is remapped to `Art/Materials/Palette.mat` on import, so models placed in map scenes show their colours in the Editor; set the same remap on a new model's import settings.

Models so far: `HouseSmall` (the starting house), `Mailbox`, `PorchLantern`, `StreetLamp`, `Character`.

## Building

```powershell
tools/build-art.ps1            # every model
tools/build-art.ps1 mailbox    # just one
```

The script finds the newest Blender under `C:\Program Files\Blender Foundation`, or uses `$env:BLENDER`. For each model it writes the palette, runs the model script in an empty scene, saves `source/<Name>.blend`, exports the FBX into Unity and renders previews. Open Unity afterwards so it imports the new files, and commit the `.meta` files it creates along with them.

## Who owns a model

Each model script sets `OWNER`:

- `"script"`: the script is the source. Its `.blend` is rebuilt on every build, so edits made in Blender are lost. Change the script instead.
- `"hand"`: the `.blend` is the source and is never rebuilt. Use this for models shaped by hand in Blender. (Exporting hand-made models is not wired up yet.)

## Conventions

- 1 Blender unit = 1 metre = 1 Unity unit. +Z is up.
- A model's front faces -Y in Blender (the Front view). It arrives in Unity facing +Z, so `Quaternion.LookRotation(direction)` points the front that way.
- A model's origin is on the ground at the centre of its footprint. Wall-mounted models (the porch lantern) have their origin where they meet the wall.
- The style aims at Two Point Museum (see *Art direction* in the design doc): chunky, rounded and bright. Shapes take a `round` radius that rounds their edges and corners, and objects are smooth-shaded: edges sharper than 50° stay crisp, and a Weighted Normal modifier keeps big flat faces flat. Props are a little oversized so they read from the overhead camera.
- Colour comes only from palette swatches: every face's UVs sit on one swatch of `Palette.png`, so all models share one material and one texture. Changing a colour in `palette.py` and rebuilding recolours every model that uses it. Add new colours at the end of the list.
- Each swatch is a soft vertical gradient, light at the top and darker at the bottom. `Builder.add` picks each vertex's point on it by its height within the part, so parts are darker at their foot; parts shorter than 0.6 m use only the middle of the gradient. Pass `shade=False` for a flat part, such as lamp glass.
- Previews render in EEVEE with a warm sun and a sky-blue fill, roughly as the game lights them, so they show the palette's real brightness.
- Swatches listed in `palette.EMISSIVE` glow. Their glow colour goes into `PaletteEmission.png`, and the client sets each model's brightness with `Art.SetGlow`, for example turning lamp glass up at night and off when the lamp is off.
- Parts that move in the game (a mailbox flag, a door) are separate objects with their origin on the pivot. Everything else is joined into one mesh.
- Swatches listed in `palette.TINTS` (skin, hair, top, top accent, bottom, shoes) are the colours a player picks for their character. The client gives each character its own copy of the palette with those swatches replaced. Other models should not use them.
- Models that bend have one armature. `Builder.add` takes the bone a shape follows (or a function that weights each vertex across a joint), `kit.armature` makes the bones and `kit.skin` binds a mesh to them. `kit.Clip` keys an action a whole pose at a time, with rotations about the model's own axes; every action exports as a take of the FBX at 60 fps.
- A model script can return poses for the previews. A pose may show or hide objects with `hide_render`, and may set `resolution` and `views` on its function for a wide shot; previews are framed on what renders.

## The starting house

`models/house_small.py` builds `HouseSmall`, the house for the S size class (4 × 3 m), with its origin at the middle of the front wall, where a plot marker sits. `Body` is one mesh; `Door` is its own object, hinged on its -X edge, opening +90° about Z (into the house). The doorway is carved out of the walls with a boolean (`carve` in the script), and the faces the cut opens take the cutter's `shadow_inside` swatch, so the recess is dark. Two empties mark where things go: `LanternMount` for the `PorchLantern` model, which the client spawns there, and `Smoke` at the top of the chimney's flue. The previews build a porch lantern on the mount so they show the whole front; it is not in the FBX. Window glass uses the glowing `window_glass` swatch. Note that the FBX export mirrors X: the lantern at +X in Blender is at -X in Unity, and rotations about Z flip sign.

## The character

`models/character.py` builds the player character with every customizable part as its own object, named `<Slot>_<Style>`: `Body` (always shown), `Face_*`, `Brows_*`, `Hair_*`, `Top_*`, `Bottom_*` and `Shoes_*`. All parts share an origin at the feet, and only the default look is visible in the `.blend`. The build prints each part's triangle count. Besides the usual previews it renders `Character_lineup.png` and `Character_lineup_overhead.png`: six example looks side by side, each with its own tinted palette. Add a part by writing a builder for it, and a look to `LOOKS` to see it in the lineup.

The parts are skinned to one armature, `Rig` (see `bones()`): Root, Hips, Spine, Head, and on each side UpperArm, LowerArm, UpperLeg, LowerLeg and Foot, named with `.L` or `.R` (+X is the character's left). Each part's shapes name their bone, or a weights function (`arm_bones`, `leg_bones`, `torso_bones`, `skirt_bones`) that blends across a joint. Bone names have no underscore, so the client never mistakes one for a part.

The animations are actions keyed in code: `Idle` (2 s loop), `Walk` (0.4 s stride covering 1.6 m, so 4 m/s at its own pace; the legs are placed by a small two-bone IK so the feet plant) and `JumpLeft` and `JumpRight` (0.73 s, played once; the client may start the next jump from its touch-down at `JUMP_CHAIN_FRAME`). The jump is keyed from `JUMP_KEYS` and sampled every frame, so parts can run on their own timing: the leading arm reaches first and furthest while the other trails a few frames behind, lower and wider (`JUMP_TRAIL`), the head lags the body, one foot leaves the ground a frame after the other, and the torso turns toward the leading arm. The two clips are mirror images, one led by each arm. `JumpRunLeft` and `JumpRunRight` are the same jump done on the move: the body and arms match, but the legs leap out of a stride (`JUMP_RUN_KEYS`), one knee driving forward and the push-off leg trailing bent, and the hips stay as low as the walk's at both ends. The client blends each with its standing version by how fast the character is going. Symmetrical poses (both sides doing the same thing at once) look robotic, so later animations should offset the sides in the same way. `Character_walk.png`, `Character_jump.png` and `Character_jump_run.png` are stills of them. To add an animation, write a `make_<name>` function, call it from `build`, rebuild, and add it to the client's `CharacterActions` (see the architecture doc).

## Brand

`brand/` holds the game's logo as SVGs, written by hand:

- `icon.svg`: the app icon, a lit lantern on its bracket, for 64 px and up.
- `icon-small.svg`: a bolder lantern without the bracket, for 16 to 48 px.
- `logo.svg`: the lantern and wordmark on a transparent background.
- `banner.svg`: the lantern and wordmark over a street at dusk, 920x430 (the Steam header capsule size). The README uses it.

Run `python art/brand/render.py` to export them to `brand/export/`: icons from 16 to 1024 px (184 px is Steam's community icon), `favicon.ico`, and the logo and banner at 1x and 2x. It draws each SVG at its exact size in headless Edge or Chrome. The wordmark uses Georgia Bold as a placeholder font.

### The game icon

The game's window and taskbar icon comes from these exports. Unity can't read the SVGs, so it uses copies of the PNGs in `client/Assets/Porchlight/Art/Icons/`, named `AppIcon-<size>.png` (16, 32, 48, 64, 128, 256, 512 and 1024). The Player Settings use `AppIcon-1024` as the Default Icon and fill each size slot of the PC, Mac & Linux Standalone icon override with its matching file. The 16 to 48 px slots get the `icon-small.svg` art.

To change the icon:

1. Edit `icon.svg` and `icon-small.svg` here. Change both so the icon looks the same at every size.
2. Run `python art/brand/render.py`.
3. Copy each new `brand/export/icon-<size>.png` over `client/Assets/Porchlight/Art/Icons/AppIcon-<size>.png`. Overwrite the files and keep their names, so their `.meta` files and the Player Settings links stay valid.
4. Let Unity reimport them by switching to the Editor. The Player Settings need no change.
5. Make a build to check it. The icon goes into the `.exe` at build time, so Play mode doesn't show it. Windows Explorer caches icons, so check the running game's taskbar icon rather than the `.exe` in Explorer.

If the icons are ever set up again from nothing, they need to import as Default textures with Read/Write on, no mipmaps and no compression.
