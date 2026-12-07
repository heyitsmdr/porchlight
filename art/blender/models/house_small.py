"""The starting house: the small (S) size class, 4 m wide and 3 m deep, with
a gable roof whose triangle faces the street, a brick chimney, a red front
door that swings open as someone walks up, and the porch lantern beside it.

Objects:
- Body: foundation, walls, gable, roof, chimney, windows, trim and the
  doorstep, one mesh. Origin on the ground at the middle of the front
  wall, which is where a plot marker sits (the house runs back from it
  along +Y in Blender, -Z in Unity). The window glass, front and side,
  uses the glowing window_glass swatch; the client lights it at night.
  The doorway is a dark recess the door swings into.
- Door: the door, its panels, round window and knob. Origin on the hinge,
  at the foot of the door's back edge on the house's -X side. Rest pose is
  closed. Open is +90 degrees about Z in Blender (it swings inward, into
  the house), which is localRotation = Euler(0, -90, 0) in Unity (the FBX
  export mirrors X, which flips the sign of rotations about Z). Its small
  window uses window_glass too.
- LanternMount: an empty where the PorchLantern model goes, on the wall
  beside the door. The client spawns the lantern there, so the lantern
  stays its own model with its own light.
- Smoke: an empty at the top of the chimney's flue, for chimney smoke
  later.

The house is sized to the S footprint (HouseSizes.FootprintCells). Bigger
size classes get their own models later.
"""

import math

import bmesh
from mathutils import Vector

NAME = "HouseSmall"
OWNER = "script"

WIDTH = 4.0                  # x, across the front
DEPTH = 3.0                  # y, back from the front wall
FOUNDATION = 0.22            # height of the stone foundation
WALL_BOTTOM = 0.18           # walls start a little inside the foundation
EAVE = 2.4                   # top of the walls, where the roof starts
PITCH = 38                   # roof pitch, degrees
RIDGE = EAVE + WIDTH / 2 * math.tan(math.radians(PITCH))
ROOF_THICKNESS = 0.16
ROOF_EAVE_OVERHANG = 0.32    # past the side walls, along the slope
ROOF_GABLE_OVERHANG = 0.28   # past the front and back walls

DOOR_WIDTH = 0.84
DOOR_HEIGHT = 1.98           # taller than a character (1.6 m)
DOOR_THICKNESS = 0.06
DOOR_BOTTOM = FOUNDATION + 0.01
DOOR_FRONT = 0.04            # the door's face sits this far back from the wall
OPENING = DOOR_WIDTH / 2 + 0.05  # half-width of the doorway
DOOR_HINGE = (-DOOR_WIDTH / 2, DOOR_FRONT + DOOR_THICKNESS, DOOR_BOTTOM)
DOOR_OPEN_DEGREES = 90

LANTERN_MOUNT = (0.74, 0.0, 1.8)
CHIMNEY = (-1.05, 2.15)      # x, y of the chimney's centre
CHIMNEY_SIZE = 0.52
CHIMNEY_TOP = RIDGE + 0.32

TRIM = "cream"


def build(kit):
    body = kit.Builder("Body")

    # Foundation and doorstep.
    body.add(kit.box((WIDTH + 0.14, DEPTH + 0.14, FOUNDATION), "stone", round=0.05),
             location=(0, DEPTH / 2, 0))
    body.add(kit.box((1.3, 0.5, 0.12), "stone", round=0.04), location=(0, -0.31, 0))

    # Walls, with the doorway carved out: a dark recess deep enough for the door to swing into.
    walls = moved(kit.box((WIDTH, DEPTH, EAVE - WALL_BOTTOM), "siding", round=0.06), (0, DEPTH / 2, WALL_BOTTOM))
    doorway = moved(kit.box((OPENING * 2, 1.4, DOOR_HEIGHT + 0.02), "shadow_inside"),
                    (0, 0.4, DOOR_BOTTOM))
    body.add(carve(walls, doorway))

    # The gable: a triangle on top of the walls, front to back.
    gable = [(-WIDTH / 2, EAVE - 0.02), (WIDTH / 2, EAVE - 0.02), (0, RIDGE)]
    body.add(kit.prism(gable, DEPTH, "siding", round=0.04), location=(0, 0, 0))

    # Trim: corner boards, a band under each gable, and the door frame.
    for x in (-WIDTH / 2, WIDTH / 2):
        for y in (0, DEPTH):
            body.add(kit.box((0.15, 0.15, EAVE - WALL_BOTTOM - 0.04), TRIM, round=0.045),
                     location=(x, y, WALL_BOTTOM + 0.02))
    for y in (-0.03, DEPTH + 0.03):
        body.add(kit.box((WIDTH + 0.12, 0.08, 0.13), TRIM, round=0.035), location=(0, y, EAVE - 0.08))
    for side in (-1, 1):
        body.add(kit.box((0.13, 0.09, DOOR_HEIGHT + 0.08), TRIM, round=0.035),
                 location=(side * (OPENING + 0.065), -0.02, FOUNDATION))
    body.add(kit.box((OPENING * 2 + 0.36, 0.1, 0.14), TRIM, round=0.04),
             location=(0, -0.025, DOOR_BOTTOM + DOOR_HEIGHT + 0.02))

    # Windows: two on the front with flower boxes, one on each side.
    for side in (-1, 1):
        window(kit, body, (side * 1.32, 0, 0), 0, flower_box=True)
        window(kit, body, (side * WIDTH / 2, DEPTH / 2, 0), side * 90, flower_box=False)
    round_window(kit, body, (0, 0, EAVE + 0.62))

    roof(kit, body)
    chimney(kit, body)
    body.build()

    # The front door, hinged on its -X edge so it swings in away from the lantern.
    door = kit.Builder("Door")
    y = DOOR_FRONT
    door.add(kit.box((DOOR_WIDTH, DOOR_THICKNESS, DOOR_HEIGHT), "door", round=0.03),
             location=(0, y + DOOR_THICKNESS / 2, DOOR_BOTTOM))
    for px in (-0.18, 0.18):
        door.add(kit.box((0.27, 0.03, 0.78), "door_dark", round=0.025),
                 location=(px, y, DOOR_BOTTOM + 0.2))
    door.add(kit.box((0.63, 0.03, 0.16), "door_dark", round=0.025),
             location=(0, y, DOOR_BOTTOM + 1.1))
    # A round window near the top, with a trim ring.
    wz = DOOR_BOTTOM + 1.6
    door.add(kit.cylinder(0.18, 0.03, TRIM, sides=20, round=0.012),
             location=(0, y + 0.005, wz), rotation=(90, 0, 0))
    door.add(kit.cylinder(0.13, 0.03, "window_glass", sides=20, round=0.008),
             location=(0, y - 0.004, wz), rotation=(90, 0, 0), shade=False)
    # Knob and a brass plate, on the free edge.
    door.add(kit.box((0.07, 0.02, 0.2), "brass", round=0.01), location=(0.31, y - 0.005, DOOR_BOTTOM + 0.88))
    door.add(kit.ellipsoid((0.045, 0.045, 0.045), "brass", rings=6, sides=10),
             location=(0.31, y - 0.06, DOOR_BOTTOM + 0.98))
    door.add(kit.cylinder(0.018, 0.05, "brass", sides=8), location=(0.31, y - 0.005, DOOR_BOTTOM + 0.98),
             rotation=(90, 0, 0))
    door_obj = door.build(origin=DOOR_HINGE)

    empty(kit, "LanternMount", LANTERN_MOUNT)
    empty(kit, "Smoke", (CHIMNEY[0], CHIMNEY[1], CHIMNEY_TOP + 0.12))

    def pose(door_open):
        def apply():
            import porch_lantern
            lantern = lantern_preview(kit, porch_lantern)
            door_obj.rotation_euler = (0, 0, math.radians(DOOR_OPEN_DEGREES if door_open else 0))

            def undo():
                door_obj.rotation_euler = (0, 0, 0)
                remove(lantern)
            return undo
        return apply

    # "" replaces the plain preview, so every preview shows the lantern.
    return {"": pose(False), "_door_open": pose(True)}


# ---------------------------------------------------------------- parts

def window(kit, body, at, turn, flower_box):
    """A window on a wall: glass in a trim frame with a cross, a sill and,
    on the front, a flower box. Built facing -Y on a wall at y=0, then
    turned `turn` degrees about Z and moved to `at` (on the wall's face)."""
    w, h, bottom = 0.62, 0.78, 1.02
    zc = bottom + h / 2
    parts = [
        (kit.box((w + 0.04, 0.04, h + 0.04), "window_glass", round=0.01), (0, -0.01, bottom - 0.02), False),
        (kit.box((0.09, 0.08, h + 0.18), TRIM, round=0.03), (-(w / 2 + 0.045), -0.03, bottom - 0.09), True),
        (kit.box((0.09, 0.08, h + 0.18), TRIM, round=0.03), ((w / 2 + 0.045), -0.03, bottom - 0.09), True),
        (kit.box((w + 0.18, 0.08, 0.09), TRIM, round=0.03), (0, -0.03, bottom + h), True),
        (kit.box((0.05, 0.06, h), TRIM, round=0.015), (0, -0.035, bottom), True),
        (kit.box((w, 0.06, 0.05), TRIM, round=0.015), (0, -0.035, zc - 0.025), True),
        (kit.box((w + 0.3, 0.17, 0.07), TRIM, round=0.03), (0, -0.07, bottom - 0.1), True),
    ]
    if flower_box:
        top = bottom - 0.1
        parts.append((kit.box((w + 0.16, 0.2, 0.2), "wood", round=0.04), (0, -0.14, top - 0.21), True))
        for k, x in enumerate((-0.26, -0.09, 0.09, 0.26)):
            parts.append((kit.ellipsoid((0.11, 0.085, 0.085), "leaf", rings=6, sides=10),
                          (x, -0.14, top + 0.01 + 0.015 * (k % 2)), True))
        for x, z in ((-0.2, 0.08), (0.02, 0.1), (0.2, 0.07)):
            parts.append((kit.ellipsoid((0.045, 0.045, 0.04), "flower", rings=5, sides=8),
                          (x, -0.2, top + z), False))
    for shape, local, shade in parts:
        body.add(moved(shape, local), location=at, rotation=(0, 0, turn), shade=shade)


def round_window(kit, body, at):
    """A round attic window in the front gable."""
    x, y, z = at
    body.add(kit.cylinder(0.3, 0.06, TRIM, sides=24, round=0.02), location=(x, y + 0.01, z), rotation=(90, 0, 0))
    body.add(kit.cylinder(0.21, 0.05, "window_glass", sides=24, round=0.01),
             location=(x, y - 0.005, z), rotation=(90, 0, 0), shade=False)
    body.add(kit.box((0.04, 0.03, 0.42), TRIM, round=0.012), location=(x, y - 0.055, z - 0.21))
    body.add(kit.box((0.42, 0.03, 0.04), TRIM, round=0.012), location=(x, y - 0.055, z - 0.02))


def roof(kit, body):
    """Two thick slabs meeting at the ridge, overhanging every wall, and a
    round cap along the ridge."""
    p = math.radians(PITCH)
    slope = (WIDTH / 2) / math.cos(p)
    length = slope + ROOF_EAVE_OVERHANG
    depth = DEPTH + 2 * ROOF_GABLE_OVERHANG
    for side in (-1, 1):
        # Downhill from the ridge toward this side's eave.
        d = Vector((side * math.cos(p), 0, -math.sin(p)))
        centre = Vector((0, DEPTH / 2, RIDGE)) + d * (length / 2)
        slab = moved(kit.box((length, depth, ROOF_THICKNESS), "roof", round=0.06), (0, 0, 0))
        body.add(slab, location=tuple(centre), rotation=(0, side * PITCH, 0))
    cap_z = RIDGE + ROOF_THICKNESS / math.cos(p) - 0.06
    body.add(kit.cylinder(0.13, depth + 0.06, "roof_dark", sides=12, round=0.05),
             location=(0, DEPTH / 2 + (depth + 0.06) / 2, cap_z), rotation=(90, 0, 0))


def chimney(kit, body):
    """A brick chimney through the -X slope, near the back, with a stone
    cap and a dark flue on top."""
    x, y = CHIMNEY
    s = CHIMNEY_SIZE
    base = EAVE + 0.4
    body.add(kit.box((s, s, CHIMNEY_TOP - base), "brick", round=0.05), location=(x, y, base))
    body.add(kit.box((s + 0.05, s + 0.05, 0.09), "brick_dark", round=0.035), location=(x, y, CHIMNEY_TOP - 0.3))
    body.add(kit.box((s + 0.14, s + 0.14, 0.12), "stone", round=0.045), location=(x, y, CHIMNEY_TOP))
    body.add(kit.box((0.28, 0.28, 0.06), "shadow_inside", round=0.02),
             location=(x, y, CHIMNEY_TOP + 0.075), shade=False)


# ---------------------------------------------------------------- helpers

def moved(bm, offset):
    """Move a shape by `offset` before it is placed. Returns the same BMesh."""
    bmesh.ops.translate(bm, verts=bm.verts, vec=Vector(offset))
    return bm


def carve(shape, cutter):
    """Cut `cutter` out of `shape` (both BMeshes, already in place) and
    return the result as a new BMesh. The faces the cut opens up take the
    cutter's swatch, so a doorway's inside is painted by its cutter."""
    import bpy

    def as_object(bm, name):
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj

    target, tool = as_object(shape, "carve_target"), as_object(cutter, "carve_tool")
    mod = target.modifiers.new("Carve", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.solver = "EXACT"
    mod.object = tool
    tool.hide_render = tool.hide_viewport = True
    out = bmesh.new()
    out.from_object(target, bpy.context.evaluated_depsgraph_get())
    for obj in (target, tool):
        mesh = obj.data
        bpy.data.objects.remove(obj)
        bpy.data.meshes.remove(mesh)
    return out


def empty(kit, name, location):
    import bpy
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = 0.2
    obj.location = location
    bpy.context.scene.collection.objects.link(obj)
    return obj


def lantern_preview(kit, porch_lantern):
    """Build the porch lantern on its mount, for the previews only (the
    previews render after the FBX is exported, so it isn't in the house)."""
    import bpy
    before = set(bpy.data.objects)
    porch_lantern.build(kit)
    made = [o for o in bpy.data.objects if o not in before]
    for o in made:
        o.location = LANTERN_MOUNT
    return made


def remove(objects):
    import bpy
    for o in objects:
        mesh = o.data
        bpy.data.objects.remove(o)
        if mesh is not None and mesh.users == 0:
            bpy.data.meshes.remove(mesh)
