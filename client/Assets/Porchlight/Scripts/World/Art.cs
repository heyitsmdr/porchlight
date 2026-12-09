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
        static Material soil;
        static Material engraving;
        static Material signPaint;
        static Font signFont;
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
        /// A material for garden soil: fully matte (no shine, no sky
        /// reflection) with a hand-painted look of clods and grit. The texture
        /// is a light grey pattern, so tint it with _BaseColor to set the
        /// soil's colour.
        /// </summary>
        public static Material Soil()
        {
            if (soil != null) return soil;
            soil = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Soil" };
            soil.SetTexture("_BaseMap", DirtTexture(128));
            soil.SetFloat("_Smoothness", 0f);
            soil.SetFloat("_Metallic", 0f);
            soil.SetFloat("_SpecularHighlights", 0f);
            soil.SetFloat("_EnvironmentReflections", 0f);
            soil.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            soil.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            return soil;
        }

        /// <summary>The font for writing on things in the world, such as the name on a door.</summary>
        public static Font SignFont => signFont != null ? signFont : signFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        /// <summary>
        /// A material for <see cref="SignFont"/> text on a TextMesh that sits
        /// on a surface, like a name engraved on a plaque. Unlike the font's
        /// own material it is hidden behind walls. It is a dark ink colour;
        /// TextMesh colours don't apply.
        /// </summary>
        public static Material Engraving() =>
            engraving != null ? engraving : engraving = Lettering("Engraving", new Color(0.2f, 0.13f, 0.07f));

        /// <summary>
        /// Like <see cref="Engraving"/>, but deep green paint, for the
        /// lettering on a street sign's cream blades. Hidden behind the
        /// blade, so the far face's mirrored text doesn't show through.
        /// (Only dark lettering works: the font's atlas carries alpha alone.)
        /// </summary>
        public static Material SignPaint() =>
            signPaint != null ? signPaint : signPaint = Lettering("Sign paint", new Color(0.1f, 0.27f, 0.17f));

        static Material Lettering(string name, Color color)
        {
            var m = new Material(Ghost()) { name = name };
            m.SetColor(BaseColorId, color);
            m.SetTexture("_BaseMap", SignFont.material.mainTexture);
            // The font's atlas is remade when it needs new characters.
            Font.textureRebuilt += f =>
            {
                if (f == signFont && m != null) m.SetTexture("_BaseMap", f.material.mainTexture);
            };
            return m;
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

        // A tiling grey pattern for soil: soft clods in a few flat bands (so it
        // reads as painted rather than photographic), a little fine grain,
        // dark specks and the odd light pebble. Seeded, so it looks the same
        // every run.
        static Texture2D DirtTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Dirt",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            var rng = new System.Random(1234);
            var clods = NoiseGrid(rng, 6);
            var grain = NoiseGrid(rng, 32);
            var pixels = new Color[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var u = (float)x / size;
                var v = (float)y / size;
                // Three flat bands of clod, from shadowed hollows to raised lumps.
                var c = TileNoise(clods, 6, u, v);
                var band = c < 0.38f ? 0.78f : c < 0.66f ? 0.88f : 0.97f;
                var g = (TileNoise(grain, 32, u, v) - 0.5f) * 0.06f;
                var value = band + g;
                pixels[y * size + x] = new Color(value, value, value, 1f);
            }

            // Specks and pebbles, each a few pixels across, wrapped at the edges.
            for (var i = 0; i < size * size / 90; i++) Dab(pixels, size, rng.Next(size), rng.Next(size), 1, 0.62f);
            for (var i = 0; i < size * size / 700; i++) Dab(pixels, size, rng.Next(size), rng.Next(size), 2, 1f);

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        static float[] NoiseGrid(System.Random rng, int period)
        {
            var grid = new float[period * period];
            for (var i = 0; i < grid.Length; i++) grid[i] = (float)rng.NextDouble();
            return grid;
        }

        // Smooth value noise that repeats every 1 in u and v.
        static float TileNoise(float[] grid, int period, float u, float v)
        {
            var fx = u * period;
            var fy = v * period;
            var x0 = Mathf.FloorToInt(fx);
            var y0 = Mathf.FloorToInt(fy);
            var tx = Mathf.SmoothStep(0f, 1f, fx - x0);
            var ty = Mathf.SmoothStep(0f, 1f, fy - y0);
            float At(int x, int y) => grid[((y % period + period) % period) * period + (x % period + period) % period];
            var a = Mathf.Lerp(At(x0, y0), At(x0 + 1, y0), tx);
            var b = Mathf.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx);
            return Mathf.Lerp(a, b, ty);
        }

        static void Dab(Color[] pixels, int size, int cx, int cy, int radius, float value)
        {
            for (var dy = -radius + 1; dy < radius; dy++)
            for (var dx = -radius + 1; dx < radius; dx++)
            {
                var x = (cx + dx + size) % size;
                var y = (cy + dy + size) % size;
                pixels[y * size + x] = new Color(value, value, value, 1f);
            }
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
