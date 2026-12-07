"""Helpers shared by every model script: an empty scene, simple low-poly
shapes painted with palette swatches, the shared palette material, and
saving, exporting and previewing a finished model.

Conventions (see art/README.md):
- 1 Blender unit = 1 metre = 1 Unity unit.
- +Z is up. A model's front faces -Y (Blender's Front view), which arrives
  in Unity facing +Z (transform.forward).
- A model's origin sits on the ground at its footprint's centre, so it can
  be dropped straight onto a position in Unity.
- Parts that move in the game (a mailbox flag, a door) are separate objects
  with their origin on the pivot. Everything else is joined into one mesh,
  so each model is as few draw calls as possible.
- Models that bend (the character) get an armature instead: Builder.add
  takes the bone each shape follows, `armature` makes the bones, and
  `Clip` keys the animations that are exported with the FBX.
- The house style aims at Two Point Museum: chunky, rounded shapes (the
  `round` argument of the shapes), smooth shading, and colour from palette
  swatches with a soft gradient, darker at the foot of each part.
"""

import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

import palette

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SOURCE_DIR = os.path.join(REPO, "art", "source")
PREVIEW_DIR = os.path.join(REPO, "art", "previews")
UNITY_ART_DIR = os.path.join(REPO, "client", "Assets", "Porchlight", "Art", "Resources")
UNITY_MODEL_DIR = os.path.join(UNITY_ART_DIR, "Models")
PALETTE_PNG = os.path.join(UNITY_ART_DIR, "Palette.png")
EMISSION_PNG = os.path.join(UNITY_ART_DIR, "PaletteEmission.png")


# ---------------------------------------------------------------- scene

def reset_scene():
    """Start from an empty scene in metres."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    return scene


# ---------------------------------------------------------------- palette

def write_palette():
    """Bake palette.py into Palette.png and PaletteEmission.png, which Unity and the previews share."""
    for name, path, emission in (("Palette", PALETTE_PNG, False), ("PaletteEmission", EMISSION_PNG, True)):
        size, px = palette.pixels(emission)
        img = bpy.data.images.get(name) or bpy.data.images.new(name, size, size, alpha=False)
        if tuple(img.size) != (size, size):
            img.scale(size, size)
        img.pixels.foreach_set(px)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()


def palette_material():
    """One material for every model: the palette texture, sampled without
    blending, and its emission texture for parts that glow."""
    mat = bpy.data.materials.get("Palette")
    if mat:
        return mat
    mat = bpy.data.materials.new("Palette")
    try:
        mat.use_nodes = True       # deprecated and always on from Blender 5.0
    except AttributeError:
        pass
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.85
    glow = nodes.new("ShaderNodeTexImage")
    glow.image = bpy.data.images.load(EMISSION_PNG, check_existing=True)
    glow.interpolation = "Closest"
    glow.extension = "EXTEND"
    glow.location = (-300, -50)
    links.new(glow.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 2.0
    tex = nodes.new("ShaderNodeTexImage")   # added last so it is the active one Workbench shows
    tex.image = bpy.data.images.load(PALETTE_PNG, check_existing=True)
    tex.interpolation = "Linear"           # smooth along each swatch's gradient; U sits mid-column
    tex.extension = "EXTEND"
    tex.location = (-300, 300)
    links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nodes.active = tex
    return mat


# ---------------------------------------------------------------- shapes
#
# Each shape function returns a new BMesh with every face painted one
# swatch. Combine them with Builder.add, which also places them.

def _paint(bm, swatch):
    layer = bm.loops.layers.uv.verify()
    u, v = palette.uv(swatch)
    for face in bm.faces:
        for loop in face.loops:
            loop[layer].uv = (u, v)
    return bm


def _round(bm, edges, radius, segments):
    """Round the given edges, and the corners where they meet."""
    if radius > 0 and edges:
        bmesh.ops.bevel(bm, geom=list(edges), offset=radius, offset_type="OFFSET",
                        segments=segments, affect="EDGES", profile=0.5, clamp_overlap=True)


def box(size, swatch, round=0.0, segments=2, bevel=None):
    """A box of size (x, y, z) with its base centred on the origin. `round`
    rounds every edge and corner with that radius: the soft, toy-like look."""
    if bevel is not None:     # older scripts: a one-step chamfer
        round, segments = bevel, 1
    bm = bmesh.new()
    sx, sy, sz = size
    m = Matrix.Translation((0, 0, sz / 2)) @ Matrix.Diagonal((sx, sy, sz, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    _round(bm, bm.edges, min(round, sx / 2.01, sy / 2.01, sz / 2.01), segments)
    return _paint(bm, swatch)


def cylinder(radius, height, swatch, sides=12, round=0.0, segments=2):
    """An upright cylinder with its base centred on the origin. `round`
    rounds the rims of both ends."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=sides,
                          radius1=radius, radius2=radius, depth=height,
                          matrix=Matrix.Translation((0, 0, height / 2)))
    rims = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-6]
    _round(bm, rims, min(round, radius * 0.9, height / 2.01), segments)
    return _paint(bm, swatch)


def cone(radius_bottom, radius_top, height, swatch, sides=12, round=0.0, segments=2):
    """A tapered cylinder (a lamp shade, a roof cap) with its base centred on the origin."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=sides,
                          radius1=radius_bottom, radius2=max(radius_top, 1e-4), depth=height,
                          matrix=Matrix.Translation((0, 0, height / 2)))
    rims = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-6]
    _round(bm, rims, min(round, min(radius_bottom, radius_top or radius_bottom) * 0.9, height / 2.01), segments)
    return _paint(bm, swatch)


def sphere(radius, swatch, rings=6, sides=10):
    """A low-poly ball centred on the origin."""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=sides, v_segments=rings, radius=radius)
    return _paint(bm, swatch)


def ellipsoid(radii, swatch, rings=10, sides=16):
    """A smooth, squashed ball centred on the origin, with radii (x, y, z):
    heads, hands, hair."""
    return squash(sphere(1.0, swatch, rings=rings, sides=sides), radii)


def squash(bm, scale):
    """Scale a shape by (x, y, z) about the origin, for example to make a
    round cylinder oval. Returns the same BMesh."""
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    return bm


def cut(bm, point, normal, swatch):
    """Cut a shape with a plane and keep the side `normal` points to. The
    opening is closed with a flat face painted `swatch`, so a cut shell
    (a hairline, the edge of a jacket) shows its thickness. Returns the
    same BMesh."""
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-5,
                           plane_co=Vector(point), plane_no=Vector(normal).normalized(),
                           clear_inner=True)
    edges = [e for e in bm.edges if e.is_boundary]
    if edges:
        made = bmesh.ops.holes_fill(bm, edges=edges, sides=0)["faces"]
        _paint_faces(bm, made, swatch)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def prism(profile, depth, swatch, front_swatch=None, round=0.0, segments=2):
    """Extrude a closed 2D profile, given as (x, z) points counter-clockwise
    seen from the front, along +Y from y=0 to y=depth. `front_swatch`
    paints the front (-Y) cap differently, for example a dark inside that
    shows when a door opens. `round` rounds the rims of both ends."""
    bm = bmesh.new()
    front = [bm.verts.new((x, 0.0, z)) for x, z in profile]
    back = [bm.verts.new((x, depth, z)) for x, z in profile]
    front_face = bm.faces.new(front)         # faces -Y
    bm.faces.new(list(reversed(back)))       # faces +Y
    n = len(profile)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], back[i], back[j], front[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    _paint(bm, swatch)
    if front_swatch:
        _paint_faces(bm, [front_face], front_swatch)
    if round > 0:
        # Beveling keeps the front cap's UVs on its (now smaller) face.
        rims = [e for e in bm.edges if abs(e.verts[0].co.y - e.verts[1].co.y) < 1e-6]
        _round(bm, rims, min(round, depth / 2.01), segments)
    return bm


def _paint_faces(bm, faces, swatch):
    layer = bm.loops.layers.uv.verify()
    u, v = palette.uv(swatch)
    for face in faces:
        for loop in face.loops:
            loop[layer].uv = (u, v)


def arch_profile(width, side_height, segments=8, scale=1.0):
    """A flat-bottomed profile with straight sides and a round top, like a
    rural mailbox seen from the front. Base centred on the origin."""
    r = width / 2
    pts = [(-r, 0.0), (r, 0.0), (r, side_height)]
    for k in range(1, segments):
        a = math.pi * k / segments
        pts.append((r * math.cos(a), side_height + r * math.sin(a)))
    pts.append((-r, side_height))
    return [(x * scale, z * scale) for x, z in pts]


class Builder:
    """Collects shapes into one mesh object. `bone` is the bone every shape
    follows unless `add` says otherwise (see `add`)."""

    def __init__(self, name, bone=None):
        self.name = name
        self.bone = bone
        self.bm = bmesh.new()
        self.weights = []           # per vertex, in order: {bone name: weight}

    def add(self, shape, location=(0, 0, 0), rotation=(0, 0, 0), shade=True, bone=None):
        """Place a shape and add it. With `shade`, each vertex picks a point
        on its swatch's gradient by height, so the part is lighter at the
        top and darker at its foot (see _shade).

        `bone` skins the shape to an armature: a bone name, or a function
        that takes a vertex's position (after placing) and returns
        {bone name: weight}. It defaults to the builder's bone."""
        m = Matrix.Translation(location) @ Matrix.LocRotScale(None, _euler(rotation), None)
        shape.transform(m)
        if shade:
            _shade(shape)
        bone = bone or self.bone
        for v in shape.verts:
            if bone is None:
                self.weights.append({})
            elif callable(bone):
                self.weights.append(_normalized(bone(v.co.copy())))
            else:
                self.weights.append({bone: 1.0})
        tmp = bpy.data.meshes.new("tmp")
        shape.to_mesh(tmp)
        shape.free()
        self.bm.from_mesh(tmp)          # appends to what is already there, in order
        bpy.data.meshes.remove(tmp)
        return self

    def build(self, origin=(0, 0, 0), smooth=True, sharp_angle=50):
        """Make the object. Its origin is placed at `origin`, given in the
        same coordinates the shapes were added in.

        Smooth shading is the house style: rounded edges shade softly,
        while edges sharper than `sharp_angle` degrees stay crisp. A
        Weighted Normal modifier keeps large flat faces flat next to their
        rounded edges; it is applied on export.

        Shapes added with a bone become vertex groups; pass the object to
        `skin` to bind it to the armature."""
        if origin != (0, 0, 0):
            bmesh.ops.translate(self.bm, verts=self.bm.verts, vec=-Vector(origin))
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = smooth
        if smooth:
            mesh.set_sharp_from_angle(angle=math.radians(sharp_angle))
        mesh.materials.append(palette_material())
        obj = bpy.data.objects.new(self.name, mesh)
        obj.location = origin
        bpy.context.scene.collection.objects.link(obj)
        if smooth:
            mod = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
            mod.mode = "FACE_AREA"
            mod.weight = 50
            mod.keep_sharp = True
        groups = {}
        for i, w in enumerate(self.weights):
            for name, weight in w.items():
                if name not in groups:
                    groups[name] = obj.vertex_groups.new(name=name)
                groups[name].add([i], weight, "REPLACE")
        return obj


def _normalized(weights):
    weights = {k: w for k, w in weights.items() if w > 1e-3}
    total = sum(weights.values())
    return {k: w / total for k, w in weights.items()} if total else {}


def smoothstep(lo, hi, x):
    """0 below `lo`, 1 above `hi`, easing between: for blending skin
    weights across a joint."""
    t = min(max((x - lo) / (hi - lo), 0.0), 1.0)
    return t * t * (3 - 2 * t)


SHADE_SPAN = 0.6   # metres: parts shorter than this get only part of the gradient


def _shade(bm):
    """Set each loop's V along its swatch's gradient by the vertex's height
    within the shape. Short parts use a narrower band of the gradient, so a
    thin board or a small knob is not dark at the bottom and pale on top."""
    if not bm.verts:
        return
    zs = [v.co.z for v in bm.verts]
    lo, hi = min(zs), max(zs)
    mid, span = (lo + hi) / 2, max(hi - lo, SHADE_SPAN)
    layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        for loop in face.loops:
            u, v = loop[layer].uv
            t = 0.5 + (loop.vert.co.z - mid) / span
            loop[layer].uv = (u, palette.v_at(palette.row_of(v), t))


def _euler(rotation_degrees):
    from mathutils import Euler
    return Euler([math.radians(a) for a in rotation_degrees], "XYZ")


# ---------------------------------------------------------------- rigs
#
# A model that bends has one armature. Its meshes are skinned to it with
# vertex groups (Builder.add's `bone`), and its animations are actions,
# keyed with Clip, that export as the FBX's takes (Unity's clips).

FPS = 60


def armature(name, bones):
    """Make an armature from (bone, head, tail, parent) tuples, in the same
    coordinates as the shapes. Bones get no roll, so with Clip a bone is
    posed by rotations about the model's own axes."""
    data = bpy.data.armatures.new(name)
    rig = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    made = {}
    for bone, head, tail, parent in bones:
        eb = data.edit_bones.new(bone)
        eb.head, eb.tail, eb.roll = Vector(head), Vector(tail), 0.0
        if parent:
            eb.parent = made[parent]
        made[bone] = eb
    bpy.ops.object.mode_set(mode="OBJECT")
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    return rig


def skin(obj, rig):
    """Bind a mesh built with bones to the armature."""
    obj.parent = rig
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = rig
    return obj


class Clip:
    """One animation of an armature: an action, keyed a frame at a time.

    A pose is {bone: (x, y, z)} rotations in degrees and an optional
    {bone: (x, y, z)} of moves in metres, both about the model's own axes
    (+X the model's left, -Y its front, +Z up), relative to the bone's
    parent. Bones a pose leaves out are keyed at rest, so every key is a
    whole pose. Rotating a bone that points down (a leg) by -X swings it
    forward; one that points up (the spine) leans forward by +X."""

    def __init__(self, rig, name, frames):
        self.rig = rig
        self.frames = frames
        self.action = bpy.data.actions.new(name)
        self.action.use_fake_user = True
        rig.animation_data_create()
        rig.animation_data.action = self.action

    def key(self, frame, rotations=None, moves=None):
        rotations, moves = rotations or {}, moves or {}
        unknown = set(rotations) | set(moves)
        for pb in self.rig.pose.bones:
            unknown.discard(pb.name)
            rest = pb.bone.matrix_local.to_3x3()
            rot = _euler(rotations.get(pb.name, (0, 0, 0))).to_matrix()
            pb.rotation_quaternion = (rest.inverted() @ rot @ rest).to_quaternion()
            pb.location = rest.inverted() @ Vector(moves.get(pb.name, (0, 0, 0)))
            pb.keyframe_insert("rotation_quaternion", frame=frame)
            pb.keyframe_insert("location", frame=frame)
        if unknown:
            raise ValueError(f"{self.action.name}: no bones named {sorted(unknown)}")

    def done(self):
        """Close the clip: set its frame range and leave the rig at rest."""
        self.action.use_frame_range = True
        self.action.frame_start, self.action.frame_end = 0, self.frames
        rest_pose(self.rig)


def rest_pose(rig):
    if rig.animation_data:
        rig.animation_data.action = None
    for pb in rig.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)


def show_clip(rig, name, frame):
    """Pose the rig at a frame of a clip, for a preview. Undo with rest_pose."""
    action = bpy.data.actions[name]
    rig.animation_data.action = action
    if hasattr(rig.animation_data, "action_slot") and action.slots:
        rig.animation_data.action_slot = action.slots[0]
    bpy.context.scene.frame_set(frame)


# ---------------------------------------------------------------- output

def save_blend(name):
    os.makedirs(SOURCE_DIR, exist_ok=True)
    path = os.path.join(SOURCE_DIR, f"{name}.blend")
    bpy.ops.wm.save_as_mainfile(filepath=path, relative_remap=True, compress=True)
    return path


def export_fbx(name):
    """Export every mesh to the Unity project, in Unity's axes and scale.
    A model with an armature also exports it, skinned, with every action
    as a take: Unity imports each as an AnimationClip named <Armature>|<Action>."""
    os.makedirs(UNITY_MODEL_DIR, exist_ok=True)
    path = os.path.join(UNITY_MODEL_DIR, f"{name}.fbx")
    rigs = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
    for rig in rigs:
        rest_pose(rig)
    bpy.context.scene.render.fps = FPS
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=False,
        object_types={"MESH", "EMPTY", "ARMATURE"} if rigs else {"MESH", "EMPTY"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="OFF",      # write the normals as shaded (smooth, sharp edges, weighted)
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        use_armature_deform_only=True,
        bake_anim=bool(rigs),
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
        path_mode="STRIP",
        embed_textures=False,
    )
    return path


def render_previews(name, poses=None, size=640):
    """Render preview PNGs into art/previews/: a close three-quarter view
    and the game's overhead angle (55 degrees down). `poses` maps a suffix
    to a function that poses the model; each pose is undone afterwards by
    its returned callable. Each shot is framed on the meshes that render
    (hide_render off), so a pose can show or hide parts or add a lineup.
    A pose function with a `resolution` attribute, (width, height), renders
    at that size instead of size x size, and one with a `views` attribute
    replaces the camera angles (a dict like the one below)."""
    scene = bpy.context.scene
    # EEVEE with a warm sun and a soft sky, roughly as URP lights the game,
    # so previews show the palette's real brightness and gradients.
    engines = {e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items}
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    # Show palette colours as they are; Blender's default (AgX) dulls and darkens them.
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    remove_lighting = _preview_lighting(scene)

    cam_data = bpy.data.cameras.new("PreviewCamera")
    cam_data.lens = 50
    cam = bpy.data.objects.new("PreviewCamera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    views = {
        "": (35.0, -30.0),          # (yaw from front, degrees; pitch down)
        "_overhead": (20.0, -55.0),
    }
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    written = []
    all_poses = {"": None}
    all_poses.update(poses or {})
    for pose_suffix, pose in all_poses.items():
        undo = pose() if pose else None
        width, height = getattr(pose, "resolution", None) or (size, size)
        scene.render.resolution_x, scene.render.resolution_y = width, height
        meshes = [o for o in scene.objects if o.type == "MESH" and not o.hide_render]
        lo = Vector((min(v[i] for o in meshes for v in _world_bounds(o)) for i in range(3)))
        hi = Vector((max(v[i] for o in meshes for v in _world_bounds(o)) for i in range(3)))
        center = (lo + hi) / 2
        extent = hi - lo
        for view_suffix, (yaw, pitch) in (getattr(pose, "views", None) or views).items():
            if width == height:
                radius = extent.length / 2
                distance = radius / math.tan(cam_data.angle / 2) * 1.1
            else:
                # Wide shots: fit the width across and the height up the frame separately.
                fov_x = cam_data.angle if width > height else 2 * math.atan(math.tan(cam_data.angle / 2) * width / height)
                fov_y = 2 * math.atan(math.tan(fov_x / 2) * height / width)
                half_w = Vector((extent.x, extent.y)).length / 2
                half_h = Vector((extent.z, min(extent.x, extent.y))).length / 2
                distance = max(half_w / math.tan(fov_x / 2), half_h / math.tan(fov_y / 2)) * 1.1
            to_camera = Vector((0, -1, 0))            # from the model toward its front
            to_camera.rotate(_euler((pitch, 0, 0)))   # negative pitch tilts it upward
            to_camera.rotate(_euler((0, 0, yaw)))
            cam.location = center + to_camera * distance
            cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
            path = os.path.join(PREVIEW_DIR, f"{name}{pose_suffix}{view_suffix}.png")
            scene.render.filepath = path
            bpy.ops.render.render(write_still=True)
            written.append(path)
        if undo:
            undo()

    bpy.data.objects.remove(cam)
    bpy.data.cameras.remove(cam_data)
    remove_lighting()
    return written


def _preview_lighting(scene):
    """A sky-blue world for soft fill and a warm sun from the front left.
    Returns a callable that removes them."""
    old_world = scene.world
    world = bpy.data.worlds.new("PreviewSky")
    scene.world = world
    try:
        world.use_nodes = True     # deprecated and always on from Blender 5.0
    except AttributeError:
        pass
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.75, 0.82, 0.95, 1.0)
    bg.inputs["Strength"].default_value = 0.9
    light = bpy.data.lights.new("PreviewSun", "SUN")
    light.energy = 3.2
    light.color = (1.0, 0.95, 0.86)
    light.angle = math.radians(8)
    sun = bpy.data.objects.new("PreviewSun", light)
    sun.rotation_euler = (math.radians(50), 0, math.radians(30))
    scene.collection.objects.link(sun)

    def remove():
        bpy.data.objects.remove(sun)
        bpy.data.lights.remove(light)
        scene.world = old_world
        bpy.data.worlds.remove(world)
    return remove


def tinted_material(name, overrides):
    """A copy of the palette material whose palette has some swatches
    recoloured, for previewing a character's appearance. Preview only: in
    the game the client makes each character's palette. Remove the
    material and its image with remove_tinted_material."""
    size, px = palette.pixels(overrides=overrides)
    img = bpy.data.images.new(f"Palette_{name}", size, size, alpha=False)
    img.pixels.foreach_set(px)
    mat = palette_material().copy()
    mat.name = f"Palette_{name}"
    for node in mat.node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image and node.image.name.startswith("Palette")                 and not node.image.name.startswith("PaletteEmission"):
            node.image = img
    return mat


def remove_tinted_material(mat):
    images = [n.image for n in mat.node_tree.nodes
              if n.type == "TEX_IMAGE" and n.image and n.image.users <= 1 and n.image.name.startswith("Palette_")]
    bpy.data.materials.remove(mat)
    for img in images:
        bpy.data.images.remove(img)


def _world_bounds(obj):
    return [obj.matrix_world @ Vector(c) for c in obj.bound_box]
