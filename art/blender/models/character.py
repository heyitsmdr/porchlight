"""The player character: a stylized person about 1.6 m tall with a big,
round head (about a quarter of their height), built from interchangeable
parts so players can change how they look.

Every part is its own object, named <Slot>_<Style>. A character shows one
part per slot (Hair and Brows may show none):

- Body: head, ears, nose, neck and hands. Always shown.
- Face_*: eyes and mouth.
- Brows_*: eyebrows, painted with the hair colour.
- Hair_*: hair styles. None is bald.
- Top_*: the torso, shoulders and arms. Arms below a short sleeve are
  painted skin, so no part hides another.
- Bottom_*: hips and legs, likewise painted skin below shorts or a skirt.
- Shoes_*: one pair of shoes.

Colour comes from the palette's character tints (palette.TINTS: skin,
hair, top, top_accent, bottom, shoes). Each character gets its own copy of
the palette with those swatches recoloured, so one mesh serves every
player and colours cost nothing extra.

All parts share the origin at the feet, so the client can parent them to
one root. The pose is relaxed and static for now: arms hang a little away
from the body, ready for a rig later.
"""

import math

import bpy
from mathutils import Quaternion, Vector

NAME = "Character"
OWNER = "script"   # this script is the source; art/source/Character.blend is rebuilt from it

HEAD = Vector((0.0, 0.0, 1.40))
HEAD_RADII = (0.20, 0.19, 0.21)     # about 0.42 m tall: a quarter of the height
WAIST = 0.70                        # where the torso starts
TORSO_HEIGHT = 0.45
TORSO_BOTTOM_R = 0.152
TORSO_TOP_R = 0.172
TORSO_DEPTH = 0.62                  # front-to-back size as a fraction of the width
SHOULDER_X = 0.185
SHOULDER_Z = 1.085
ARM_ANGLE = 9                       # degrees out from the body
ARM_LENGTH = 0.47                   # shoulder to wrist
HIP_X = 0.085                       # centre of each leg

# What the default character wears; the rest are hidden in the .blend and previews.
DEFAULT = ["Body", "Face_Dot", "Brows_Soft", "Hair_Short", "Top_Tee", "Bottom_Pants", "Shoes_Sneakers"]

# Example looks for the lineup preview: parts and tint colours (sRGB 0-255).
SKIN = [(247, 214, 190), (232, 190, 156), (204, 150, 112), (160, 108, 76), (116, 76, 54), (84, 56, 42)]
HAIR = {"black": (40, 34, 36), "brown": (92, 62, 44), "auburn": (150, 72, 44),
        "blonde": (222, 184, 112), "grey": (176, 172, 168), "teal": (64, 132, 136)}
LOOKS = [
    (["Face_Dot", "Brows_Soft", "Hair_Short", "Top_Tee", "Bottom_Pants", "Shoes_Sneakers"],
     {"skin": SKIN[1], "hair": HAIR["brown"], "top": (214, 162, 74), "bottom": (82, 98, 124), "shoes": (176, 82, 64)}),
    (["Face_Oval", "Brows_Arched", "Hair_Bob", "Top_Cardigan", "Bottom_Skirt", "Shoes_Boots"],
     {"skin": SKIN[0], "hair": HAIR["auburn"], "top": (122, 148, 112), "top_accent": (236, 222, 196),
      "bottom": (112, 74, 98), "shoes": (122, 82, 56)}),
    (["Face_Dot", "Brows_Soft", "Hair_Curls", "Top_Sweater", "Bottom_Pants", "Shoes_Sneakers"],
     {"skin": SKIN[4], "hair": HAIR["black"], "top": (184, 96, 64), "bottom": (98, 104, 72), "shoes": (230, 226, 214)}),
    (["Face_Oval", "Brows_Soft", "Hair_Bun", "Top_Tee", "Bottom_Shorts", "Shoes_Sneakers"],
     {"skin": SKIN[2], "hair": HAIR["blonde"], "top": (98, 132, 168), "bottom": (176, 152, 110), "shoes": (236, 232, 222)}),
    (["Face_Dot", "Brows_Arched", "Hair_Long", "Top_Sweater", "Bottom_Pants", "Shoes_Boots"],
     {"skin": SKIN[5], "hair": HAIR["teal"], "top": (112, 74, 98), "bottom": (58, 60, 72), "shoes": (54, 46, 44)}),
    (["Face_Oval", "Hair_Curls", "Brows_Soft", "Top_Cardigan", "Bottom_Pants", "Shoes_Boots"],
     {"skin": SKIN[3], "hair": HAIR["grey"], "top": (150, 72, 44), "top_accent": (214, 162, 74),
      "bottom": (82, 98, 124), "shoes": (122, 82, 56)}),
]


# ---------------------------------------------------------------- helpers

def arm_dir(side):
    a = math.radians(ARM_ANGLE)
    return Vector((side * math.sin(a), 0.0, -math.cos(a)))


def arm_rotation(side):
    """Rotation (degrees) that turns a shape built along +Z to hang along the arm."""
    return (0, 180 - side * ARM_ANGLE, 0)


def shoulder(side):
    return Vector((side * SHOULDER_X, 0.0, SHOULDER_Z))


def on_head(x, z, lift=0.0, roll=0.0):
    """A point on the front of the head, `x` across and `z` up from its
    centre, raised `lift` off the surface, and the rotation (degrees) that
    turns a shape's -Y (its front) to face out of the head there. `roll`
    turns it about that outward direction, for example to slant a brow."""
    a, b, c = HEAD_RADII
    y = -b * math.sqrt(max(1 - (x / a) ** 2 - (z / c) ** 2, 0.0))
    p = Vector((x, y, z))
    n = Vector((x / a ** 2, y / b ** 2, z / c ** 2)).normalized()
    q = Vector((0, -1, 0)).rotation_difference(n) @ Quaternion(Vector((0, 1, 0)), math.radians(roll))
    return HEAD + p + n * lift, tuple(math.degrees(r) for r in q.to_euler("XYZ"))


def torso(kit, swatch, grow=1.0):
    bm = kit.cone(TORSO_BOTTOM_R * grow, TORSO_TOP_R * grow, TORSO_HEIGHT, swatch, sides=20, round=0.06)
    return kit.squash(bm, (1.0, TORSO_DEPTH, 1.0))


def torso_front(x, z, grow=1.0):
    """y of the torso's front surface at (x, z)."""
    r = (TORSO_BOTTOM_R + (TORSO_TOP_R - TORSO_BOTTOM_R) * (z - WAIST) / TORSO_HEIGHT) * grow
    return -TORSO_DEPTH * r * math.sqrt(max(1 - (x / r) ** 2, 0.0))


def arm_piece(kit, b, side, start, length, r_top, r_end, swatch, round=0.012):
    """A tapered piece of arm from `start` to `start + length` metres down from the shoulder."""
    b.add(kit.cone(r_top, r_end, length, swatch, sides=10, round=round),
          location=shoulder(side) + arm_dir(side) * start, rotation=arm_rotation(side))


def shoulders(kit, b, swatch):
    for side in (-1, 1):
        b.add(kit.ellipsoid((0.064, 0.06, 0.06), swatch, rings=8, sides=12),
              location=shoulder(side) - Vector((side * 0.006, 0, 0.008)))


def head_shell(kit, grow, rings=12, sides=20):
    a, b, c = HEAD_RADII
    return kit.ellipsoid((a * grow, b * grow, c * grow), "hair", rings=rings, sides=sides)


def hairline(front, back):
    """A plane through the hairline, relative to the head's centre: it is
    `front` high over the forehead and `back` high at the nape. Returns
    (point, normal) with the normal pointing into the hair."""
    dz = back - front
    return (0.0, -0.25, front), (0.0, -dz, 0.5)


def cap(kit, grow=1.07, front=0.075, back=-0.09):
    bm = head_shell(kit, grow)
    point, normal = hairline(front, back)
    return kit.cut(bm, point, normal, "hair")


# ---------------------------------------------------------------- parts

def build_body(kit):
    b = kit.Builder("Body")
    b.add(kit.ellipsoid(HEAD_RADII, "skin", rings=12, sides=20), location=HEAD)
    for side in (-1, 1):
        b.add(kit.ellipsoid((0.03, 0.045, 0.055), "skin", rings=6, sides=10),
              location=HEAD + Vector((side * 0.195, 0.01, -0.015)))
        b.add(kit.ellipsoid((0.042, 0.05, 0.062), "skin", rings=6, sides=10),
              location=shoulder(side) + arm_dir(side) * (ARM_LENGTH + 0.045), rotation=arm_rotation(side))
    loc, rot = on_head(0.0, -0.035, lift=-0.004)
    b.add(kit.ellipsoid((0.028, 0.026, 0.024), "skin", rings=6, sides=10), location=loc, rotation=rot)
    b.add(kit.cylinder(0.055, 0.17, "skin", sides=12), location=(0, 0, 1.09))
    return b.build()


def build_face(kit, name, eye_radii, eye_z, mouth_radii):
    b = kit.Builder(name)
    for side in (-1, 1):
        x = side * 0.068
        loc, rot = on_head(x, eye_z, lift=0.002)
        b.add(kit.ellipsoid(eye_radii, "eye", rings=6, sides=10), location=loc, rotation=rot)
        # A small highlight keeps the eyes from looking flat and dead.
        loc, rot = on_head(x + side * 0.008 + 0.004, eye_z + eye_radii[2] * 0.35, lift=0.011)
        b.add(kit.ellipsoid((0.008, 0.004, 0.008), "cream", rings=4, sides=6), location=loc, rotation=rot)
    loc, rot = on_head(0.0, -0.095, lift=-0.001)
    b.add(kit.ellipsoid(mouth_radii, "mouth", rings=4, sides=10), location=loc, rotation=rot)
    return b.build()


def build_brows(kit, name, pieces):
    """`pieces` are (x, z, length, roll) for the brow over the +X eye; they are mirrored."""
    b = kit.Builder(name)
    for side in (-1, 1):
        for x, z, length, roll in pieces:
            loc, rot = on_head(side * x, z, lift=0.004, roll=side * roll)
            b.add(kit.box((length, 0.014, 0.015), "hair", round=0.007),
                  location=loc - Vector((0, 0, 0.0075)), rotation=rot)
    return b.build()


def build_hair(kit):
    made = []

    b = kit.Builder("Hair_Short")
    b.add(cap(kit, front=0.065), location=HEAD)
    made.append(b.build())

    def bob_sides(bottom):
        bm = head_shell(kit, 1.13)
        kit.cut(bm, (0, -0.04, 0), (0, 1, 0), "hair")           # keep the back: the face stays open
        return kit.cut(bm, (0, 0, bottom), (0, 0, 1), "hair")   # length

    b = kit.Builder("Hair_Bob")
    b.add(cap(kit, grow=1.10, front=0.05), location=HEAD)    # low front: bangs
    b.add(bob_sides(-0.15), location=HEAD)
    made.append(b.build())

    b = kit.Builder("Hair_Long")
    b.add(cap(kit, grow=1.10), location=HEAD)
    b.add(bob_sides(-0.24), location=HEAD)
    b.add(kit.box((0.34, 0.1, 0.30), "hair", round=0.045), location=HEAD + Vector((0, 0.12, -0.42)))
    made.append(b.build())

    b = kit.Builder("Hair_Bun")
    b.add(cap(kit, front=0.09, back=-0.06), location=HEAD)
    b.add(kit.ellipsoid((0.085, 0.08, 0.08), "hair", rings=8, sides=12), location=HEAD + Vector((0, 0.11, 0.20)))
    made.append(b.build())

    # Curls: little balls over a close cap, wherever the cap has hair.
    b = kit.Builder("Hair_Curls")
    front, back = 0.08, -0.10
    b.add(cap(kit, grow=1.03, front=front, back=back), location=HEAD)
    point, normal = (Vector(v) for v in hairline(front, back))
    normal.normalize()
    a, bb, c = HEAD_RADII
    count = 110
    golden = math.pi * (3 - math.sqrt(5))
    for i in range(count):
        z = 1 - 2 * (i + 0.5) / count
        r = math.sqrt(1 - z * z)
        unit = Vector((math.cos(golden * i) * r, math.sin(golden * i) * r, z))
        p = Vector((unit.x * a, unit.y * bb, unit.z * c)) * 1.05
        if (p - point).dot(normal) < 0.015:
            continue
        b.add(kit.sphere(0.046, "hair", rings=4, sides=7), location=HEAD + p)
    made.append(b.build())
    return made


def build_tops(kit):
    made = []

    b = kit.Builder("Top_Tee")
    b.add(torso(kit, "top"), location=(0, 0, WAIST))
    b.add(kit.cylinder(0.068, 0.035, "top", sides=14, round=0.012), location=(0, 0, 1.125))
    shoulders(kit, b, "top")
    for side in (-1, 1):
        arm_piece(kit, b, side, 0.0, 0.17, 0.066, 0.062, "top")
        arm_piece(kit, b, side, 0.10, ARM_LENGTH - 0.10, 0.05, 0.044, "skin")
    made.append(b.build())

    b = kit.Builder("Top_Sweater")
    b.add(torso(kit, "top"), location=(0, 0, WAIST))
    b.add(kit.squash(kit.cone(0.161, 0.159, 0.06, "top", sides=20, round=0.02), (1, TORSO_DEPTH, 1)),
          location=(0, 0, WAIST - 0.012))                                              # ribbed hem
    b.add(kit.cylinder(0.072, 0.055, "top", sides=14, round=0.02), location=(0, 0, 1.105))
    shoulders(kit, b, "top")
    for side in (-1, 1):
        arm_piece(kit, b, side, 0.0, ARM_LENGTH - 0.03, 0.064, 0.054, "top")
        arm_piece(kit, b, side, ARM_LENGTH - 0.075, 0.06, 0.059, 0.058, "top")    # cuff
    made.append(b.build())

    # Cardigan: an open front over a shirt in the accent colour.
    b = kit.Builder("Top_Cardigan")
    b.add(torso(kit, "top_accent"), location=(0, 0, WAIST))
    grow = 1.04
    gap = 0.03          # half the opening at the front; it closes toward the back
    for side in (-1, 1):
        half = kit.cut(torso(kit, "top", grow), (side * gap, -0.2, 0), (side, 0.15, 0), "top")
        b.add(half, location=(0, 0, WAIST))
    b.add(kit.cylinder(0.068, 0.04, "top_accent", sides=14, round=0.014), location=(0, 0, 1.12))
    for z in (0.80, 0.92, 1.04):
        x = gap + 0.02
        b.add(kit.ellipsoid((0.011, 0.006, 0.011), "brass", rings=4, sides=8),
              location=(x, torso_front(x, z, grow) - 0.002, z))
    shoulders(kit, b, "top")
    for side in (-1, 1):
        arm_piece(kit, b, side, 0.0, ARM_LENGTH - 0.03, 0.065, 0.055, "top")
    made.append(b.build())
    return made


def build_bottoms(kit):
    made = []

    def pelvis(b):
        b.add(kit.squash(kit.cone(0.156, 0.152, 0.14, "bottom", sides=20, round=0.04), (1, 0.66, 1)),
              location=(0, 0, 0.60))

    b = kit.Builder("Bottom_Pants")
    pelvis(b)
    for side in (-1, 1):
        b.add(kit.cone(0.064, 0.082, 0.58, "bottom", sides=12, round=0.02), location=(side * HIP_X, 0, 0.06))
    made.append(b.build())

    b = kit.Builder("Bottom_Shorts")
    pelvis(b)
    for side in (-1, 1):
        b.add(kit.cone(0.086, 0.088, 0.24, "bottom", sides=12, round=0.025), location=(side * HIP_X, 0, 0.42))
        b.add(kit.cone(0.054, 0.066, 0.40, "skin", sides=12), location=(side * HIP_X, 0, 0.06))
    made.append(b.build())

    b = kit.Builder("Bottom_Skirt")
    pelvis(b)
    b.add(kit.squash(kit.cone(0.25, 0.16, 0.36, "bottom", sides=20, round=0.03), (1, 0.78, 1)),
          location=(0, 0, 0.40))
    for side in (-1, 1):
        b.add(kit.cone(0.054, 0.068, 0.56, "skin", sides=12), location=(side * HIP_X, 0, 0.06))
    made.append(b.build())
    return made


def build_shoes(kit):
    made = []

    b = kit.Builder("Shoes_Sneakers")
    for side in (-1, 1):
        x = side * HIP_X
        b.add(kit.box((0.116, 0.24, 0.035), "cream", round=0.016), location=(x, -0.038, 0))
        b.add(kit.box((0.116, 0.24, 0.085), "shoes", round=0.038), location=(x, -0.038, 0.02))
    made.append(b.build())

    b = kit.Builder("Shoes_Boots")
    for side in (-1, 1):
        x = side * HIP_X
        b.add(kit.box((0.132, 0.256, 0.035), "sole_dark", round=0.012), location=(x, -0.035, 0))
        b.add(kit.box((0.126, 0.245, 0.10), "shoes", round=0.045), location=(x, -0.035, 0.015))
        b.add(kit.cylinder(0.074, 0.20, "shoes", sides=12, round=0.02), location=(x, 0.0, 0.05))
    made.append(b.build())
    return made


# ---------------------------------------------------------------- build

def build(kit):
    parts = [build_body(kit),
             build_face(kit, "Face_Dot", (0.026, 0.012, 0.032), 0.02, (0.03, 0.007, 0.007)),
             build_face(kit, "Face_Oval", (0.02, 0.012, 0.041), 0.018, (0.022, 0.007, 0.0065)),
             build_brows(kit, "Brows_Soft", [(0.07, 0.085, 0.055, 4)]),
             build_brows(kit, "Brows_Arched", [(0.052, 0.082, 0.032, -18), (0.083, 0.086, 0.032, 14)])]
    parts += build_hair(kit) + build_tops(kit) + build_bottoms(kit) + build_shoes(kit)
    objs = {o.name: o for o in parts}

    for o in parts:
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print(f"[art]   {o.name:<16} {tris:>5} tris")
    default_tris = sum(sum(len(p.vertices) - 2 for p in objs[n].data.polygons) for n in DEFAULT)
    print(f"[art]   default character: {default_tris} tris")

    for o in parts:
        shown = o.name in DEFAULT
        o.hide_render = not shown
        o.hide_set(not shown)

    def lineup():
        scene = bpy.context.scene
        shown = [o for o in parts if not o.hide_render]
        for o in shown:
            o.hide_render = True
        made, mats = [], []
        spacing = 0.75
        for i, (names, colors) in enumerate(LOOKS):
            mat = kit.tinted_material(f"look{i}", colors)
            mats.append(mat)
            offset = Vector(((i - (len(LOOKS) - 1) / 2) * spacing, 0, 0))
            for name in ["Body"] + names:
                dup = objs[name].copy()
                scene.collection.objects.link(dup)
                dup.hide_render = False
                dup.location = objs[name].location + offset
                dup.material_slots[0].link = "OBJECT"
                dup.material_slots[0].material = mat
                made.append(dup)

        def undo():
            for o in made:
                bpy.data.objects.remove(o)
            for m in mats:
                kit.remove_tinted_material(m)
            for o in shown:
                o.hide_render = False
        return undo

    lineup.resolution = (1800, 720)
    lineup.views = {"": (8.0, -12.0), "_overhead": (8.0, -55.0)}
    return {"_lineup": lineup}
