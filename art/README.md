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

Models so far: `Mailbox`, `PorchLantern`, `StreetLamp`, `Character`.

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
- A model script can return poses for the previews. A pose may show or hide objects with `hide_render`, and may set `resolution` and `views` on its function for a wide shot; previews are framed on what renders.

## The character

`models/character.py` builds the player character with every customizable part as its own object, named `<Slot>_<Style>`: `Body` (always shown), `Face_*`, `Brows_*`, `Hair_*`, `Top_*`, `Bottom_*` and `Shoes_*`. All parts share an origin at the feet, and only the default look is visible in the `.blend`. The build prints each part's triangle count. Besides the usual previews it renders `Character_lineup.png` and `Character_lineup_overhead.png`: six example looks side by side, each with its own tinted palette. Add a part by writing a builder for it, and a look to `LOOKS` to see it in the lineup.

## Brand

`brand/` holds the game's logo as SVGs, written by hand:

- `icon.svg`: the app icon, a lit lantern on its bracket, for 64 px and up.
- `icon-small.svg`: a bolder lantern without the bracket, for 16 to 48 px.
- `logo.svg`: the lantern and wordmark on a transparent background.
- `banner.svg`: the lantern and wordmark over a street at dusk, 920x430 (the Steam header capsule size). The README uses it.

Run `python art/brand/render.py` to export them to `brand/export/`: icons from 16 to 1024 px (184 px is Steam's community icon), `favicon.ico`, and the logo and banner at 1x and 2x. It draws each SVG at its exact size in headless Edge or Chrome. The wordmark uses Georgia Bold as a placeholder font.
