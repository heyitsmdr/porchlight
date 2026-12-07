using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Loads models built by art/blender (see art/README.md). Every model
    /// is coloured by one shared palette texture, so all of them use the
    /// same material. Swatches that glow (lamp glass) come from a second
    /// texture; each model's glow is off until <see cref="SetGlow"/> turns
    /// it up. Models are loaded from Resources for now.
    /// </summary>
    public static class Art
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        static Material palette;
        static Material windowGlass;
        static Material cellCursor;
        static Material ghost;
        static MaterialPropertyBlock block;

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
            UsePalette(go);
            return go;
        }

        /// <summary>
        /// Gives every renderer under a model the shared palette material:
        /// for models placed in a map scene rather than spawned.
        /// </summary>
        public static void UsePalette(GameObject go)
        {
            var material = PaletteMaterial();
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = material;
        }

        /// <summary>
        /// Sets how brightly a renderer's glowing parts shine: 0 is off,
        /// about 1 is lit in daylight, and higher values bloom at night.
        /// Uses a property block, so the shared material is untouched.
        /// </summary>
        public static void SetGlow(Renderer r, float intensity, Color? tint = null)
        {
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, (tint ?? Color.white) * intensity);
            r.SetPropertyBlock(block);
        }

        /// <summary>A material for placeholder window panes: dark glass that glows warm when lit.</summary>
        public static Material WindowGlass()
        {
            if (windowGlass != null) return windowGlass;
            windowGlass = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Window glass" };
            windowGlass.SetColor(BaseColorId, new Color(0.22f, 0.25f, 0.3f));
            windowGlass.SetFloat("_Smoothness", 0.7f);
            EnableEmission(windowGlass, null);
            return windowGlass;
        }

        /// <summary>
        /// A material for the cell cursor: unlit and see-through, with a soft
        /// rounded square that fades out toward its edges. Tint it with
        /// _BaseColor; its alpha sets how strong it is.
        /// </summary>
        public static Material CellCursor()
        {
            if (cellCursor != null) return cellCursor;
            cellCursor = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Cell cursor" };
            cellCursor.SetFloat("_Surface", 1f); // transparent
            cellCursor.SetFloat("_Blend", 0f);   // alpha
            cellCursor.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            cellCursor.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            cellCursor.SetFloat("_ZWrite", 0f);
            cellCursor.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            cellCursor.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            cellCursor.SetTexture("_BaseMap", SoftSquare(64));
            return cellCursor;
        }

        /// <summary>
        /// A material for placement previews: unlit, plain and see-through.
        /// Tint it with _BaseColor; its alpha sets how strong it is.
        /// </summary>
        public static Material Ghost()
        {
            if (ghost != null) return ghost;
            ghost = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Placement ghost" };
            ghost.SetFloat("_Surface", 1f); // transparent
            ghost.SetFloat("_Blend", 0f);   // alpha
            ghost.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            ghost.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            ghost.SetFloat("_ZWrite", 0f);
            ghost.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ghost.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return ghost;
        }

        // A white rounded square whose alpha eases from full in the middle to
        // nothing at the edges, so the cursor reads as a soft glow on the grass.
        static Texture2D SoftSquare(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Soft square", wrapMode = TextureWrapMode.Clamp };
            const float corner = 0.28f, feather = 0.22f; // in half-widths
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                // Distance outside a rounded square, in half-widths from the centre.
                var px = Mathf.Abs((x + 0.5f) / size * 2f - 1f);
                var py = Mathf.Abs((y + 0.5f) / size * 2f - 1f);
                var inner = 1f - corner - feather;
                var dx = Mathf.Max(px - inner, 0f);
                var dy = Mathf.Max(py - inner, 0f);
                var d = Mathf.Sqrt(dx * dx + dy * dy) - corner;
                var a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d / feather));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return tex;
        }

        static Material PaletteMaterial()
        {
            if (palette != null) return palette;
            palette = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Palette" };
            palette.SetTexture("_BaseMap", Resources.Load<Texture2D>("Palette"));
            palette.SetFloat("_Smoothness", 0.15f);
            EnableEmission(palette, Resources.Load<Texture2D>("PaletteEmission"));
            return palette;
        }

        static void EnableEmission(Material m, Texture2D map)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            if (map != null) m.SetTexture("_EmissionMap", map);
            m.SetColor(EmissionColorId, Color.black); // off until SetGlow
        }
    }
}
