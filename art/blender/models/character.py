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
one root. They are skinned to one armature, `Rig` (see BONES), and the
rig's actions export as the character's animations (see the bottom of
this file). The rest pose is relaxed: arms hang a little away from the body.

Bone names have no underscore, so the client never mistakes one for a part.
"""

import math

import bpy
from mathutils import Quaternion, Vector

import kit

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
HIP_Z = 0.62                        # hip joints
KNEE_Z = 0.34
ANKLE_Z = 0.08
SPINE_Z = 0.75                      # where the spine bends from the hips
NECK_Z = 1.09                       # where the head turns
ELBOW = 0.235                       # shoulder to elbow, along the arm
THIGH = HIP_Z - KNEE_Z
SHIN = KNEE_Z - ANKLE_Z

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
          location=shoulder(side) + arm_dir(side) * start, rotation=arm_rotation(side), bone=arm_bones(side))


def shoulders(kit, b, swatch):
    for side in (-1, 1):
        b.add(kit.ellipsoid((0.064, 0.06, 0.06), swatch, rings=8, sides=12),
              location=shoulder(side) - Vector((side * 0.006, 0, 0.008)), bone=arm_bones(side))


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


# ---------------------------------------------------------------- rig

def side_name(side):
    """+X is the character's left: they face -Y."""
    return "L" if side > 0 else "R"


def bones():
    """(bone, head, tail, parent) for the armature."""
    out = [
        ("Root", (0, 0, 0), (0, 0, 0.2), None),
        ("Hips", (0, 0, HIP_Z), (0, 0, SPINE_Z), "Root"),
        ("Spine", (0, 0, SPINE_Z), (0, 0, NECK_Z), "Hips"),
        ("Head", (0, 0, NECK_Z), (0, 0, HEAD.z + 0.22), "Spine"),
    ]
    for side in (1, -1):
        s = side_name(side)
        out += [
            (f"UpperArm.{s}", shoulder(side), shoulder(side) + arm_dir(side) * ELBOW, "Spine"),
            (f"LowerArm.{s}", shoulder(side) + arm_dir(side) * ELBOW,
             shoulder(side) + arm_dir(side) * (ARM_LENGTH + 0.1), f"UpperArm.{s}"),
            (f"UpperLeg.{s}", (side * HIP_X, 0, HIP_Z), (side * HIP_X, 0, KNEE_Z), "Hips"),
            (f"LowerLeg.{s}", (side * HIP_X, 0, KNEE_Z), (side * HIP_X, 0, ANKLE_Z), f"UpperLeg.{s}"),
            (f"Foot.{s}", (side * HIP_X, 0, ANKLE_Z), (side * HIP_X, -0.13, ANKLE_Z), f"LowerLeg.{s}"),
        ]
    return out


# Skin weights: each shape follows one bone, or blends across a joint by
# where its vertices are. Blends span a few centimetres either side of the
# joint, so a bent elbow or knee stays round instead of creasing.

def torso_bones(co):
    """The torso bends from the spine joint; its hem stays with the hips."""
    t = kit.smoothstep(WAIST - 0.02, WAIST + 0.12, co.z)
    return {"Hips": 1 - t, "Spine": t}


def arm_bones(side):
    s = side_name(side)

    def weights(co):
        t = (co - shoulder(side)).dot(arm_dir(side))     # how far down the arm
        shoulder_t = kit.smoothstep(-0.05, 0.04, t)
        elbow_t = kit.smoothstep(ELBOW - 0.05, ELBOW + 0.05, t)
        return {"Spine": 1 - shoulder_t, f"UpperArm.{s}": shoulder_t * (1 - elbow_t), f"LowerArm.{s}": elbow_t}
    return weights


def leg_bones(side):
    s = side_name(side)

    def weights(co):
        hip_t = kit.smoothstep(HIP_Z - 0.06, HIP_Z + 0.03, co.z)
        knee_t = kit.smoothstep(KNEE_Z - 0.05, KNEE_Z + 0.05, co.z)
        ankle_t = kit.smoothstep(ANKLE_Z - 0.01, ANKLE_Z + 0.05, co.z)
        return {"Hips": hip_t, f"UpperLeg.{s}": knee_t * (1 - hip_t),
                f"LowerLeg.{s}": ankle_t * (1 - knee_t), f"Foot.{s}": 1 - ankle_t}
    return weights


def skirt_bones(co):
    """A skirt hangs from the hips, its hem pulled a little by the nearer leg."""
    side = 1 if co.x > 0 else -1
    pull = 0.45 * kit.smoothstep(0.0, 0.2, abs(co.x)) * kit.smoothstep(HIP_Z, 0.40, co.z)
    return {"Hips": 1 - pull, f"UpperLeg.{side_name(side)}": pull}


# ---------------------------------------------------------------- parts

def build_body(kit):
    b = kit.Builder("Body", bone="Head")
    b.add(kit.ellipsoid(HEAD_RADII, "skin", rings=12, sides=20), location=HEAD)
    for side in (-1, 1):
        b.add(kit.ellipsoid((0.03, 0.045, 0.055), "skin", rings=6, sides=10),
              location=HEAD + Vector((side * 0.195, 0.01, -0.015)))
        b.add(kit.ellipsoid((0.042, 0.05, 0.062), "skin", rings=6, sides=10),
              location=shoulder(side) + arm_dir(side) * (ARM_LENGTH + 0.045), rotation=arm_rotation(side),
              bone=f"LowerArm.{side_name(side)}")
    loc, rot = on_head(0.0, -0.035, lift=-0.004)
    b.add(kit.ellipsoid((0.028, 0.026, 0.024), "skin", rings=6, sides=10), location=loc, rotation=rot)
    b.add(kit.cylinder(0.055, 0.17, "skin", sides=12), location=(0, 0, 1.09),
          bone=lambda co: {"Spine": 1 - kit.smoothstep(NECK_Z - 0.01, NECK_Z + 0.05, co.z),
                           "Head": kit.smoothstep(NECK_Z - 0.01, NECK_Z + 0.05, co.z)})
    return b.build()


def build_face(kit, name, eye_radii, eye_z, mouth_radii):
    b = kit.Builder(name, bone="Head")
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
    b = kit.Builder(name, bone="Head")
    for side in (-1, 1):
        for x, z, length, roll in pieces:
            loc, rot = on_head(side * x, z, lift=0.004, roll=side * roll)
            b.add(kit.box((length, 0.014, 0.015), "hair", round=0.007),
                  location=loc - Vector((0, 0, 0.0075)), rotation=rot)
    return b.build()


def build_hair(kit):
    made = []

    b = kit.Builder("Hair_Short", bone="Head")
    b.add(cap(kit, front=0.065), location=HEAD)
    made.append(b.build())

    def bob_sides(bottom):
        bm = head_shell(kit, 1.13)
        kit.cut(bm, (0, -0.04, 0), (0, 1, 0), "hair")           # keep the back: the face stays open
        return kit.cut(bm, (0, 0, bottom), (0, 0, 1), "hair")   # length

    b = kit.Builder("Hair_Bob", bone="Head")
    b.add(cap(kit, grow=1.10, front=0.05), location=HEAD)    # low front: bangs
    b.add(bob_sides(-0.15), location=HEAD)
    made.append(b.build())

    b = kit.Builder("Hair_Long", bone="Head")
    b.add(cap(kit, grow=1.10), location=HEAD)
    b.add(bob_sides(-0.24), location=HEAD)
    b.add(kit.box((0.34, 0.1, 0.30), "hair", round=0.045), location=HEAD + Vector((0, 0.12, -0.42)))
    made.append(b.build())

    b = kit.Builder("Hair_Bun", bone="Head")
    b.add(cap(kit, front=0.09, back=-0.06), location=HEAD)
    b.add(kit.ellipsoid((0.085, 0.08, 0.08), "hair", rings=8, sides=12), location=HEAD + Vector((0, 0.11, 0.20)))
    made.append(b.build())

    # Curls: little balls over a close cap, wherever the cap has hair.
    b = kit.Builder("Hair_Curls", bone="Head")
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

    b = kit.Builder("Top_Tee", bone=torso_bones)
    b.add(torso(kit, "top"), location=(0, 0, WAIST))
    b.add(kit.cylinder(0.068, 0.035, "top", sides=14, round=0.012), location=(0, 0, 1.125))
    shoulders(kit, b, "top")
    for side in (-1, 1):
        arm_piece(kit, b, side, 0.0, 0.17, 0.066, 0.062, "top")
        arm_piece(kit, b, side, 0.10, ARM_LENGTH - 0.10, 0.05, 0.044, "skin")
    made.append(b.build())

    b = kit.Builder("Top_Sweater", bone=torso_bones)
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
    b = kit.Builder("Top_Cardigan", bone=torso_bones)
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

    b = kit.Builder("Bottom_Pants", bone="Hips")
    pelvis(b)
    for side in (-1, 1):
        b.add(kit.cone(0.064, 0.082, 0.58, "bottom", sides=12, round=0.02), location=(side * HIP_X, 0, 0.06),
              bone=leg_bones(side))
    made.append(b.build())

    b = kit.Builder("Bottom_Shorts", bone="Hips")
    pelvis(b)
    for side in (-1, 1):
        b.add(kit.cone(0.086, 0.088, 0.24, "bottom", sides=12, round=0.025), location=(side * HIP_X, 0, 0.42),
              bone=leg_bones(side))
        b.add(kit.cone(0.054, 0.066, 0.40, "skin", sides=12), location=(side * HIP_X, 0, 0.06), bone=leg_bones(side))
    made.append(b.build())

    b = kit.Builder("Bottom_Skirt", bone="Hips")
    pelvis(b)
    b.add(kit.squash(kit.cone(0.25, 0.16, 0.36, "bottom", sides=20, round=0.03), (1, 0.78, 1)),
          location=(0, 0, 0.40), bone=skirt_bones)
    for side in (-1, 1):
        b.add(kit.cone(0.054, 0.068, 0.56, "skin", sides=12), location=(side * HIP_X, 0, 0.06), bone=leg_bones(side))
    made.append(b.build())
    return made


def build_shoes(kit):
    made = []

    b = kit.Builder("Shoes_Sneakers")
    for side in (-1, 1):
        x = side * HIP_X
        foot = f"Foot.{side_name(side)}"
        b.add(kit.box((0.116, 0.24, 0.035), "cream", round=0.016), location=(x, -0.038, 0), bone=foot)
        b.add(kit.box((0.116, 0.24, 0.085), "shoes", round=0.038), location=(x, -0.038, 0.02), bone=foot)
    made.append(b.build())

    b = kit.Builder("Shoes_Boots")
    for side in (-1, 1):
        x = side * HIP_X
        foot = f"Foot.{side_name(side)}"
        b.add(kit.box((0.132, 0.256, 0.035), "sole_dark", round=0.012), location=(x, -0.035, 0), bone=foot)
        b.add(kit.box((0.126, 0.245, 0.10), "shoes", round=0.045), location=(x, -0.035, 0.015), bone=foot)
        b.add(kit.cylinder(0.074, 0.20, "shoes", sides=12, round=0.02), location=(x, 0.0, 0.05), bone=leg_bones(side))
    made.append(b.build())
    return made


# ---------------------------------------------------------------- animation
#
# Each clip is an action on the rig, exported as a take of Character.fbx.
# The client finds clips by name (Idle, Walk, Jump), so a new animation is
# a new function here plus a line in the client's list of moves. Times are
# in frames at kit.FPS (60). Looping clips end on the pose they start with.

WALK_FRAMES = 24          # one full stride (both feet): 0.4 s
WALK_STRIDE = 1.6         # metres travelled per stride; at 0.4 s that is 4 m/s, the game's walking speed
WALK_STANCE = 0.35        # share of the stride a foot is on the ground
WALK_LIFT = 0.15          # how high a foot rises as it swings forward
JUMP_CHAIN_FRAME = 32     # the jump's touch-down; the client's CharacterActions.Jump starts the next jump from here (0.53 s)


def leg_ik(forward, drop):
    """Angles (degrees) that put the ankle `forward` metres in front of the
    hip joint and `drop` metres below it, knee bending forward: the thigh's
    forward swing, the knee's bend, and the shin's own forward swing (so
    the foot can be turned back to level)."""
    reach = min(math.hypot(forward, drop), THIGH + SHIN - 1e-4)
    toward = math.atan2(forward, drop)              # 0 is straight down, + is forward
    hip = math.acos((THIGH ** 2 + reach ** 2 - SHIN ** 2) / (2 * THIGH * reach))
    ankle = math.acos((SHIN ** 2 + reach ** 2 - THIGH ** 2) / (2 * SHIN * reach))
    thigh, shin = toward + hip, toward - ankle
    return math.degrees(thigh), math.degrees(thigh - shin), math.degrees(shin)


def legs(pose, side, forward, lift, hips_z, hips_pitch=0.0, toe=0.0):
    """Pose one leg so its ankle is `forward` of the hip and `lift` off the
    ground, with the hips' joint at `hips_z`, and the foot level (or `toe`
    degrees toe-down)."""
    s = side_name(side)
    thigh, knee, shin = leg_ik(forward, hips_z - (ANKLE_Z + lift))
    pose[f"UpperLeg.{s}"] = (-thigh - hips_pitch, 0, 0)
    pose[f"LowerLeg.{s}"] = (knee, 0, 0)
    pose[f"Foot.{s}"] = (shin + toe, 0, 0)


def make_idle(rig):
    """Standing still: a slow breath and a little sway. 2 s."""
    frames = 120
    clip = kit.Clip(rig, "Idle", frames)
    for f in range(0, frames + 1, 4):
        breath = math.sin(2 * math.pi * f / frames)
        sway = math.sin(2 * math.pi * f / frames + 1.2)
        clip.key(f, {
            "Spine": (1.2 * breath, 0, 0.6 * sway),
            "Head": (-0.8 * breath, 1.0 * sway, 0),
            "UpperArm.L": (0, -1.5 * breath, 0), "UpperArm.R": (0, 1.5 * breath, 0),
            "LowerArm.L": (-4, 0, 0), "LowerArm.R": (-4, 0, 0),
        }, {"Hips": (0, 0, -0.004 * (1 + breath))})
    clip.done()


def make_walk(rig):
    """A brisk, bouncy walk, close to a jog, as the short-legged characters
    need to cover 4 m/s. The client speeds it up or slows it down to match
    how fast the character is moving, so its feet don't slide."""
    clip = kit.Clip(rig, "Walk", WALK_FRAMES)
    stance_travel = WALK_STRIDE * WALK_STANCE
    for f in range(WALK_FRAMES + 1):
        p = f / WALK_FRAMES
        # Hips are lowest mid-stance and highest while both feet are off the ground.
        hips_z = HIP_Z - 0.105 + 0.02 * math.cos(4 * math.pi * (p - 0.425))
        lean = 7.0
        pose = {}
        for side, offset in ((1, 0.0), (-1, 0.5)):
            q = (p + offset) % 1.0                  # this foot's phase: 0 is heel strike
            if q < WALK_STANCE:
                t = q / WALK_STANCE
                forward, lift, toe = stance_travel * (0.5 - t), 0.0, 0.0
            else:
                t = (q - WALK_STANCE) / (1 - WALK_STANCE)
                ease = t * t * (3 - 2 * t)
                forward = stance_travel * (ease - 0.5)
                lift = WALK_LIFT * math.sin(math.pi * min(t * 1.25, 1.0))
                toe = 25 * math.sin(math.pi * t) * (1 - t)
            legs(pose, side, forward, lift, hips_z, toe=toe)
        swing = math.cos(2 * math.pi * p)            # +1 when the left foot lands
        twist = 6 * swing
        pose["Hips"] = (0, 0, -twist)
        pose["Spine"] = (lean, 0, 1.8 * twist)
        pose["Head"] = (-lean * 0.6, 0, -0.8 * twist)
        pose["UpperArm.L"] = (32 * swing, 0, 0)        # the arm opposite the leading foot swings forward
        pose["UpperArm.R"] = (-32 * swing, 0, 0)
        pose["LowerArm.L"] = (-45 - 15 * max(-swing, 0), 0, 0)
        pose["LowerArm.R"] = (-45 - 15 * max(swing, 0), 0, 0)
        clip.key(f, pose, {"Hips": (0, 0, hips_z - HIP_Z)})
    clip.done()


# The jump's key poses, by frame. Arms are given for the leading arm; the
# other arm follows (JUMP_TRAIL), so the two sides never move as one.
JUMP_KEYS = [
    (0, {}),
    (7, dict(rise=-0.09, spine=14, head=-8, arms=28, elbows=-18)),                                   # dip
    (11, dict(rise=0.05, spine=-3, head=-3, arms=-50, elbows=-25, spread=10, toe=28)),               # spring
    (23, dict(rise=0.38, feet_forward=0.04, feet_up=0.10, spine=5, arms=-65, elbows=-30, spread=18,
              twist=7, tilt=3)),                                                                     # tuck at the top
    (JUMP_CHAIN_FRAME, dict(rise=0.03, feet_forward=0.03, spine=2, arms=-35, elbows=-25, spread=12, toe=10,
                            twist=3)),                                                               # touch down
    (35, dict(rise=-0.08, spine=13, head=-5, arms=14, elbows=-22, spread=4)),                        # land
    (44, {}),
]

# How the trailing side differs: it moves a few frames behind, reaches
# less far and spreads wider, with a softer elbow. The head lags the
# body, and the trailing foot leaves and lands a frame late.
JUMP_TRAIL = dict(arm_delay=4, arm_reach=0.55, arm_spread=1.5, elbow_extra=-14, head_delay=3, foot_delay=1)

# The legs of a running jump, on the same frames as JUMP_KEYS. A leap out
# of a stride instead of a two-footed hop: the push-off ("back") leg is
# the one on the leading arm's side, the other ("front") leg drives its
# knee forward. Each foot is given as forward of the hip and lift off the
# ground (on top of the body's own rise); while a foot is down it slides
# back under the body, as the character keeps moving at walking speed.
# `base` is the hips' height under the jump's rise, matching the walk's
# lower, bent-legged stance at both ends so the blend in and out is soft.
JUMP_RUN_KEYS = [
    (0, dict(base=-0.10, lean=7, front_fwd=-0.12, front_up=0.06, back_fwd=0.20)),
    (7, dict(base=-0.06, lean=9, front_fwd=0.04, front_up=0.14, front_toe=10, back_fwd=0.00)),           # dip, pushing
    (11, dict(base=-0.06, lean=6, front_fwd=0.20, front_up=0.28, back_fwd=-0.28, back_toe=32)),          # take off
    (23, dict(base=-0.05, lean=4, front_fwd=0.18, front_up=0.30, back_fwd=-0.16, back_up=0.32,
              back_toe=35)),                                                                         # leap
    (JUMP_CHAIN_FRAME, dict(base=-0.06, lean=4, front_fwd=0.24, back_fwd=-0.10, back_up=0.22, back_toe=15)),  # touch down
    (35, dict(base=-0.04, lean=8, front_fwd=0.12, back_fwd=0.02, back_up=0.14)),                    # land
    (44, dict(base=-0.10, lean=7, front_fwd=-0.18, back_fwd=0.18, back_up=0.06)),
]


def jump_value(name, frame, table=JUMP_KEYS):
    """A JUMP_KEYS (or JUMP_RUN_KEYS) value at any frame, eased between the keys."""
    keys = [(f, v.get(name, 0.0)) for f, v in table]
    frame = min(max(frame, keys[0][0]), keys[-1][0])
    for (f0, v0), (f1, v1) in zip(keys, keys[1:]):
        if f0 <= frame <= f1:
            return v0 + (v1 - v0) * kit.smoothstep(f0, f1, frame)
    return keys[-1][1]


def make_jump(rig, name, lead, running=False):
    """A quick hop on the spot: a short dip, a spring with the arms swung
    forward and out, a small tuck, and a landing squash. 0.73 s. `lead`
    is the side (+1 left, -1 right) whose arm leads; the client has both
    and alternates them, so chained jumps don't repeat. It plays over
    whatever the legs were doing, and the next jump may start from the
    touch-down (JUMP_CHAIN_FRAME).

    `running` makes the version for jumping on the move: the same body
    and arms, but the legs leap out of a stride (JUMP_RUN_KEYS) instead
    of staying together and straight. The client blends the two by how
    fast the character is going."""
    frames = JUMP_KEYS[-1][0]
    clip = kit.Clip(rig, name, frames)
    t = JUMP_TRAIL
    for f in range(frames + 1):
        v = lambda key, at=f: jump_value(key, at)
        r = lambda key, at=f: jump_value(key, at, JUMP_RUN_KEYS)
        rise = v("rise") + (r("base") if running else 0.0)
        hips_z = HIP_Z + rise
        lean = r("lean") if running else 0.0
        pose = {
            # Turn and lean a little toward the leading arm, so the body isn't square on.
            "Spine": (v("spine") + lean, lead * v("tilt"), -lead * v("twist")),
            "Head": (v("head", f - t["head_delay"]), -lead * v("tilt") * 0.6, lead * v("twist") * 0.5),
        }
        for side in (1, -1):
            s = side_name(side)
            leading = side == lead
            at = f if leading else f - t["arm_delay"]
            reach = 1.0 if leading else t["arm_reach"]
            spread = v("spread", at) * (1.0 if leading else t["arm_spread"])
            pose[f"UpperArm.{s}"] = (v("arms", at) * reach, -side * spread, 0)
            pose[f"LowerArm.{s}"] = (v("elbows", at) + (0 if leading else t["elbow_extra"]), 0, 0)
            if running:
                # The push-off leg is on the leading arm's side, as in a stride
                # the arm swings with the opposite leg. Feet leave the ground
                # only with the jump's own rise.
                leg = "back" if leading else "front"
                lift = max(v("rise"), 0.0) + r(f"{leg}_up")
                legs(pose, side, r(f"{leg}_fwd"), lift, hips_z, toe=r(f"{leg}_toe"))
                continue
            # Feet stay on the ground while the hips are below rest height.
            at = f if leading else f - t["foot_delay"]
            lift = max(v("rise", at), 0.0) + v("feet_up", at)
            legs(pose, side, v("feet_forward", at), lift, hips_z, toe=v("toe", at))
        clip.key(f, pose, {"Hips": (0, 0, rise)})
    clip.done()


# ---------------------------------------------------------------- build

def build(kit):
    parts = [build_body(kit),
             build_face(kit, "Face_Dot", (0.026, 0.012, 0.032), 0.02, (0.03, 0.007, 0.007)),
             build_face(kit, "Face_Oval", (0.02, 0.012, 0.041), 0.018, (0.022, 0.007, 0.0065)),
             build_brows(kit, "Brows_Soft", [(0.07, 0.085, 0.055, 4)]),
             build_brows(kit, "Brows_Arched", [(0.052, 0.082, 0.032, -18), (0.083, 0.086, 0.032, 14)])]
    parts += build_hair(kit) + build_tops(kit) + build_bottoms(kit) + build_shoes(kit)
    objs = {o.name: o for o in parts}

    rig = kit.armature("Rig", bones())
    for o in parts:
        kit.skin(o, rig)
    make_idle(rig)
    make_walk(rig)
    make_jump(rig, "JumpLeft", 1)
    make_jump(rig, "JumpRight", -1)
    make_jump(rig, "JumpRunLeft", 1, running=True)
    make_jump(rig, "JumpRunRight", -1, running=True)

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

    def clip_pose(name, frame, yaw):
        def pose():
            kit.show_clip(rig, name, frame)
            return lambda: kit.rest_pose(rig)
        pose.views = {"": (yaw, -10.0)}
        return pose

    # Side-on stills of the animations: mid-stride, and the top of the jump, standing and running.
    return {"_lineup": lineup, "_walk": clip_pose("Walk", 3, 80.0), "_jump": clip_pose("JumpLeft", 23, 35.0),
            "_jump_run": clip_pose("JumpRunLeft", 23, 80.0)}
