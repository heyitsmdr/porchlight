"""The shared colour palette for every Porchlight model.

Models never set colours directly. Each face is mapped to a named swatch,
and build.py bakes these swatches into two small textures that every model
in Unity shares:
- Palette.png: the colour of each swatch;
- PaletteEmission.png: black, except for swatches that glow (lamp glass,
  windows), which hold their glow colour. The client turns the glow up at
  night and off when a light is off.
Changing a colour here and rebuilding recolours every model that uses it.

Swatches are laid out in a GRID x GRID image, SWATCH pixels each, in the
order listed. Append new colours at the end so existing ones keep their
place; reordering moves every model's UVs.

The palette is warm and soft (see docs/game-design.md, Art direction):
colour stays mostly flat and lighting adds the depth.
"""

GRID = 8          # swatches per row and per column
SWATCH = 16       # pixels per swatch side; 16 keeps colours clean down to small mip levels

# name -> sRGB colour, 0-255. Order matters (see above).
COLORS = [
    ("wood",          (168, 114,  76)),
    ("wood_dark",     (122,  82,  56)),
    ("wood_light",    (210, 166, 116)),
    ("mailbox",       ( 92, 128, 156)),   # dusty blue
    ("mailbox_dark",  ( 70,  99, 126)),
    ("iron",          ( 58,  56,  60)),   # lamp posts, lantern frames
    ("metal_dark",    ( 74,  70,  72)),
    ("flag_red",      (226,  88,  64)),
    ("cream",         (246, 230, 198)),
    ("brass",         (216, 172,  88)),
    ("shadow_inside", ( 38,  33,  35)),   # the dark inside of boxes, seen through open doors
    ("glass_warm",    (255, 214, 140)),   # lamp glass; glows
    ("stone",         (182, 172, 158)),
    # Character tints: each player's appearance replaces these (see TINTS).
    ("skin",          (232, 190, 156)),
    ("hair",          ( 92,  62,  44)),
    ("top",           (214, 162,  74)),
    ("top_accent",    (236, 222, 196)),
    ("bottom",        ( 82,  98, 124)),
    ("shoes",         (176,  82,  64)),
    # Fixed character colours.
    ("eye",           ( 40,  32,  34)),
    ("mouth",         (150,  78,  72)),
    ("sole_dark",     ( 54,  46,  44)),
]

# Swatches that glow: name -> emission colour, sRGB 0-255. Brightness is
# set in the client, so these only give the colour of the glow.
EMISSIVE = {
    "glass_warm": (255, 186, 96),
}

# Swatches a character's appearance recolours. Character models paint the
# parts players can recolour with these, and the client gives each
# character its own copy of the palette with these swatches replaced. The
# colours above are the defaults the previews and other models see.
TINTS = ("skin", "hair", "top", "top_accent", "bottom", "shoes")

assert len(COLORS) <= GRID * GRID, "palette is full: raise GRID"
_INDEX = {name: i for i, (name, _) in enumerate(COLORS)}
assert all(name in _INDEX for name in EMISSIVE), "EMISSIVE names a colour that isn't in COLORS"
assert all(name in _INDEX for name in TINTS), "TINTS names a colour that isn't in COLORS"


def index(name):
    try:
        return _INDEX[name]
    except KeyError:
        raise KeyError(f"unknown palette colour {name!r}; add it to art/blender/lib/palette.py") from None


def uv(name):
    """The UV coordinate at the centre of a swatch (origin bottom-left, as in Blender)."""
    i = index(name)
    col, row = i % GRID, i // GRID
    u = (col + 0.5) / GRID
    v = 1.0 - (row + 0.5) / GRID   # row 0 is the top row of the image
    return (u, v)


def pixels(emission=False, overrides=None):
    """RGBA float pixels for the palette image (or its emission image),
    bottom row first, as bpy.types.Image expects. `overrides` maps swatch
    names to other colours, as a character's appearance does with TINTS."""
    for name in overrides or {}:
        index(name)
    size = GRID * SWATCH
    out = [0.0] * (size * size * 4)
    for o in range(3, len(out), 4):
        out[o] = 1.0
    for i, (name, rgb) in enumerate(COLORS):
        if emission:
            rgb = EMISSIVE.get(name)
            if rgb is None:
                continue
        elif overrides and name in overrides:
            rgb = overrides[name]
        col, row = i % GRID, i // GRID
        r, g, b = (c / 255.0 for c in rgb)
        for py in range(SWATCH):
            y = size - 1 - (row * SWATCH + py)      # flip: image rows count from the bottom
            for px in range(SWATCH):
                x = col * SWATCH + px
                o = (y * size + x) * 4
                out[o:o + 4] = (r, g, b, 1.0)
    return size, out
