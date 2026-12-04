using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Loads models built by art/blender (see art/README.md). Every model
    /// is coloured by one shared palette texture, so all of them use the
    /// same material. Models are loaded from Resources for now.
    /// </summary>
    public static class Art
    {
        static Material palette;

        /// <summary>
        /// Places a copy of the model <paramref name="name"/> under
        /// <paramref name="parent"/>, or returns null if it isn't built yet,
        /// so callers can fall back to placeholder shapes.
        /// </summary>
        public static GameObject Spawn(string name, Transform parent, Vector3 localPosition, Quaternion localRotation)
        {
            var prefab = Resources.Load<GameObject>("Models/" + name);
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, parent, false);
            go.name = name;
            go.transform.SetLocalPositionAndRotation(localPosition, localRotation);
            var material = PaletteMaterial();
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = material;
            return go;
        }

        static Material PaletteMaterial()
        {
            if (palette != null) return palette;
            palette = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Palette" };
            palette.SetTexture("_BaseMap", Resources.Load<Texture2D>("Palette"));
            palette.SetFloat("_Smoothness", 0.15f);
            return palette;
        }
    }
}
