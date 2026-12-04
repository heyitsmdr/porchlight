"""The shared colour palette for every Porchlight model.

Models never set colours directly. Each face is mapped to a named swatch,
and build.py bakes these swatches into one small texture (Palette.png)
that every model in Unity shares. Changing a colour here and rebuilding
recolours every model that uses it.

Swatches are laid out in a GRID x GRID image, SWATCH pixels each, in the
order listed. Append new colours at the end so existing ones keep their
place; reordering moves every model's UVs.
"""

GRID = 8          # swatches per row and per column
SWATCH = 16       # pixels per swatch side; 16 keeps colours clean down to small mip levels

# name -> sRGB colour, 0-255. Order matters (see above).
COLORS = [
    ("wood_post",      (122,  86,  58)),
    ("wood_post_dark", ( 88,  60,  41)),
    ("mailbox_blue",   ( 78,  99, 140)),
    ("mailbox_blue_dark", ( 56,  72, 104)),
    ("metal_dark",     ( 52,  54,  60)),
    ("flag_red",       (214,  58,  45)),
    ("cream",          (236, 222, 190)),
    ("brass",          (196, 158,  72)),
    ("shadow_inside",  ( 30,  32,  38)),   # the dark inside of boxes, seen through open doors
]

assert len(COLORS) <= GRID * GRID, "palette is full: raise GRID"
_INDEX = {name: i for i, (name, _) in enumerate(COLORS)}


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


def pixels():
    """RGBA float pixels for the palette image, bottom row first, as bpy.types.Image expects."""
    size = GRID * SWATCH
    out = [0.0] * (size * size * 4)
    for i, (_, rgb) in enumerate(COLORS):
        col, row = i % GRID, i // GRID
        r, g, b = (c / 255.0 for c in rgb)
        for py in range(SWATCH):
            y = size - 1 - (row * SWATCH + py)      # flip: image rows count from the bottom
            for px in range(SWATCH):
                x = col * SWATCH + px
                o = (y * size + x) * 4
                out[o:o + 4] = (r, g, b, 1.0)
    return size, out
