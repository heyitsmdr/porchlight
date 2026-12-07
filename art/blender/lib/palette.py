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

The palette aims at the Two Point Museum look (see docs/game-design.md,
Art direction): bright, saturated but warm colours, never pure black.

Each swatch is a soft vertical gradient, light at the top and darker at
the bottom (SHADE_TOP, SHADE_BOTTOM). Models pick a point on it per vertex
by height (kit.py), so every part is a little darker at its foot, like a
painted toy. Emission swatches stay flat.
"""

GRID = 8          # swatches per row and per column
SWATCH = 32       # pixels per swatch side: room for a smooth gradient, clean down to small mip levels
SHADE_TOP = 1.06     # brightness at the top of a swatch's gradient
SHADE_BOTTOM = 0.78  # and at the bottom
INSET = 4         # pixels kept clear at a swatch's top and bottom, so filtering never reaches a neighbour

# name -> sRGB colour, 0-255. Order matters (see above).
COLORS = [
    ("wood",          (200, 128,  74)),
    ("wood_dark",     (150,  90,  56)),
    ("wood_light",    (236, 184, 120)),
    ("mailbox",       ( 54, 148, 176)),   # bright teal blue
    ("mailbox_dark",  ( 36, 112, 140)),
    ("iron",          ( 54,  70,  92)),   # lamp posts, lantern frames: deep slate blue, not black
    ("metal_dark",    ( 78,  88, 104)),
    ("flag_red",      (240,  76,  58)),
    ("cream",         (255, 240, 208)),
    ("brass",         (250, 196,  76)),
    ("shadow_inside", ( 40,  34,  44)),   # the dark inside of boxes, seen through open doors
    ("glass_warm",    (255, 222, 150)),   # lamp glass; glows
    ("stone",         (222, 206, 180)),
    # Character tints: each player's appearance replaces these (see TINTS).
    ("skin",          (244, 196, 160)),
    ("hair",          (110,  66,  42)),
    ("top",           (240, 170,  60)),
    ("top_accent",    (250, 236, 206)),
    ("bottom",        ( 70, 110, 170)),
    ("shoes",         (214,  84,  64)),
    # Fixed character colours.
    ("eye",           ( 36,  30,  40)),
    ("mouth",         (170,  76,  74)),
    ("sole_dark",     ( 60,  50,  52)),
    # Houses.
    ("siding",        (238, 196, 142)),   # warm tan walls, the main menu porch's colour made brighter
    ("roof",          ( 80, 108, 150)),   # slate-blue shingles
    ("roof_dark",     ( 60,  82, 120)),
    ("door",          (214,  72,  60)),   # the front door: cherry red
    ("door_dark",     (176,  54,  48)),
    ("window_glass",  ( 72,  92, 122)),   # dark blue glass by day; glows warm at night
    ("brick",         (204, 104,  78)),
    ("brick_dark",    (160,  78,  62)),
    ("leaf",          (104, 176,  86)),
    ("flower",        (250, 128, 160)),
]

# Swatches that glow: name -> emission colour, sRGB 0-255. Brightness is
# set in the client, so these only give the colour of the glow.
EMISSIVE = {
    "glass_warm": (255, 190, 100),
    "window_glass": (255, 170, 92),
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


def uv(name, t=0.5):
    """The UV coordinate of a swatch (origin bottom-left, as in Blender):
    the centre of its column, at height `t` on its gradient (0 the dark
    bottom, 1 the light top)."""
    i = index(name)
    return ((i % GRID + 0.5) / GRID, v_at(i // GRID, t))


def v_at(row, t):
    """The V coordinate at height `t` (0 to 1) on the gradient of a swatch row."""
    size = GRID * SWATCH
    bottom = 1.0 - (row + 1) / GRID + INSET / size   # row 0 is the top row of the image
    top = 1.0 - row / GRID - INSET / size
    return bottom + (top - bottom) * min(max(t, 0.0), 1.0)


def row_of(v):
    """The swatch row a V coordinate falls in."""
    return min(GRID - 1, max(0, int((1.0 - v) * GRID)))


def _shade(rgb, t):
    """A colour at height t on its gradient: darker toward the bottom, and a
    touch lighter toward white at the top."""
    k = SHADE_BOTTOM + (SHADE_TOP - SHADE_BOTTOM) * t
    if k <= 1.0:
        return tuple(c * k for c in rgb)
    lift = k - 1.0
    return tuple(c + (1.0 - c) * lift for c in rgb)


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
        base = tuple(c / 255.0 for c in rgb)
        for py in range(SWATCH):
            # py counts down from the swatch's top; t runs 0 (bottom) to 1 (top).
            t = 1.0 - min(max((py + 0.5 - INSET) / (SWATCH - 2 * INSET), 0.0), 1.0)
            r, g, b = base if emission else _shade(base, t)
            y = size - 1 - (row * SWATCH + py)      # flip: image rows count from the bottom
            for px in range(SWATCH):
                x = col * SWATCH + px
                o = (y * size + x) * 4
                out[o:o + 4] = (r, g, b, 1.0)
    return size, out
