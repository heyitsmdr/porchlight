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
    """Bake palette.py into Palette.png, which Unity and the previews share."""
    size, px = palette.pixels()
    img = bpy.data.images.get("Palette") or bpy.data.images.new("Palette", size, size, alpha=False)
    if tuple(img.size) != (size, size):
        img.scale(size, size)
    img.pixels.foreach_set(px)
    os.makedirs(os.path.dirname(PALETTE_PNG), exist_ok=True)
    img.filepath_raw = PALETTE_PNG
    img.file_format = "PNG"
    img.save()
    return img


def palette_material():
    """One material for every model: the palette texture, sampled without blending."""
    mat = bpy.data.materials.get("Palette")
    if mat:
        return mat
    img = bpy.data.images.load(PALETTE_PNG, check_existing=True)
    mat = bpy.data.materials.new("Palette")
    try:
        mat.use_nodes = True       # deprecated and always on from Blender 5.0
    except AttributeError:
        pass
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = 0.85
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = img
    tex.interpolation = "Closest"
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


def box(size, swatch, bevel=0.0):
    """A box of size (x, y, z) with its base centred on the origin."""
    bm = bmesh.new()
    sx, sy, sz = size
    m = Matrix.Translation((0, 0, sz / 2)) @ Matrix.Diagonal((sx, sy, sz, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect="EDGES", profile=0.5)
    return _paint(bm, swatch)


def prism(profile, depth, swatch, front_swatch=None):
    """Extrude a closed 2D profile, given as (x, z) points counter-clockwise
    seen from the front, along +Y from y=0 to y=depth. `front_swatch`
    paints the front (-Y) cap differently, for example a dark inside that
    shows when a door opens."""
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
    """Collects shapes into one mesh object."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()

    def add(self, shape, location=(0, 0, 0), rotation=(0, 0, 0)):
        m = Matrix.Translation(location) @ Matrix.LocRotScale(None, _euler(rotation), None)
        shape.transform(m)
        tmp = bpy.data.meshes.new("tmp")
        shape.to_mesh(tmp)
        shape.free()
        self.bm.from_mesh(tmp)          # appends to what is already there
        bpy.data.meshes.remove(tmp)
        return self

    def build(self, origin=(0, 0, 0)):
        """Make the object. Its origin is placed at `origin`, given in the
        same coordinates the shapes were added in."""
        if origin != (0, 0, 0):
            bmesh.ops.translate(self.bm, verts=self.bm.verts, vec=-Vector(origin))
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for poly in mesh.polygons:
            poly.use_smooth = False          # flat shaded: the low-poly look
        mesh.materials.append(palette_material())
        obj = bpy.data.objects.new(self.name, mesh)
        obj.location = origin
        bpy.context.scene.collection.objects.link(obj)
        return obj


def _euler(rotation_degrees):
    from mathutils import Euler
    return Euler([math.radians(a) for a in rotation_degrees], "XYZ")


# ---------------------------------------------------------------- output

def save_blend(name):
    os.makedirs(SOURCE_DIR, exist_ok=True)
    path = os.path.join(SOURCE_DIR, f"{name}.blend")
    bpy.ops.wm.save_as_mainfile(filepath=path, relative_remap=True, compress=True)
    return path


def export_fbx(name):
    """Export every mesh to the Unity project, in Unity's axes and scale."""
    os.makedirs(UNITY_MODEL_DIR, exist_ok=True)
    path = os.path.join(UNITY_MODEL_DIR, f"{name}.fbx")
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=False,
        object_types={"MESH", "EMPTY"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="STRIP",
        embed_textures=False,
    )
    return path


def render_previews(name, poses=None, size=640):
    """Render preview PNGs into art/previews/: a close three-quarter view
    and the game's overhead angle (55 degrees down). `poses` maps a suffix
    to a function that poses the model; each pose is undone afterwards by
    its returned callable."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.display.shading.cavity_type = "WORLD"
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.image_settings.file_format = "PNG"

    meshes = [o for o in scene.objects if o.type == "MESH"]
    lo = Vector((min(v[i] for o in meshes for v in _world_bounds(o)) for i in range(3)))
    hi = Vector((max(v[i] for o in meshes for v in _world_bounds(o)) for i in range(3)))
    center = (lo + hi) / 2
    radius = (hi - lo).length / 2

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
        for view_suffix, (yaw, pitch) in views.items():
            distance = radius / math.tan(cam_data.angle / 2) * 1.1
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
    return written


def _world_bounds(obj):
    return [obj.matrix_world @ Vector(c) for c in obj.bound_box]
