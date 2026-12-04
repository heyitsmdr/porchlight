"""Build Porchlight models with Blender, without opening its window.

    blender --background --factory-startup --python art/blender/build.py -- [model ...]

Or use tools/build-art.ps1, which finds Blender for you. With no model
names, every script in art/blender/models/ is built.

For each model this:
1. writes the shared palette texture (Palette.png) into the Unity project,
2. runs the model script in an empty scene,
3. saves art/source/<Name>.blend,
4. exports client/Assets/Porchlight/Art/Resources/Models/<Name>.fbx,
5. renders previews into art/previews/.
"""

import importlib
import os
import sys
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, "lib"), os.path.join(HERE, "models")]

import kit  # noqa: E402


def model_names():
    folder = os.path.join(HERE, "models")
    return sorted(f[:-3] for f in os.listdir(folder) if f.endswith(".py") and not f.startswith("_"))


def build(module_name, previews=True):
    module = importlib.import_module(module_name)
    owner = getattr(module, "OWNER", "script")
    if owner != "script":
        print(f"[art] {module.NAME}: hand-made (OWNER={owner!r}); its .blend is the source, not rebuilding it")
        return
    print(f"[art] building {module.NAME}")
    kit.reset_scene()
    kit.write_palette()
    poses = module.build(kit) or {}
    print(f"[art]   saved    {os.path.relpath(kit.save_blend(module.NAME), kit.REPO)}")
    print(f"[art]   exported {os.path.relpath(kit.export_fbx(module.NAME), kit.REPO)}")
    if previews:
        for path in kit.render_previews(module.NAME, poses):
            print(f"[art]   preview  {os.path.relpath(path, kit.REPO)}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    previews = "--no-previews" not in argv
    names = [a for a in argv if not a.startswith("--")]
    available = model_names()
    wanted = [n.lower() for n in names] or available
    unknown = [n for n in wanted if n not in available]
    if unknown:
        print(f"[art] unknown model(s): {', '.join(unknown)}. Available: {', '.join(available)}")
        sys.exit(2)
    failed = []
    for name in wanted:
        try:
            build(name, previews)
        except Exception:
            traceback.print_exc()
            failed.append(name)
    if failed:
        print(f"[art] FAILED: {', '.join(failed)}")
        sys.exit(1)
    print("[art] done")


main()
