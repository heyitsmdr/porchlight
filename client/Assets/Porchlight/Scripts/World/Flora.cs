using System.Collections.Generic;
using Porchlight.Client.Maps;
using UnityEngine;
using UnityEngine.Rendering;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Scatters wild plants over a map's open grass: tufts of long grass,
    /// patches of wildflowers, the odd shrub and stone. Scenery only: it has
    /// no colliders, the server knows nothing of it, and characters walk
    /// through it. Plants keep off streets, lots, town buildings and
    /// anything else in the scene, and land in the same places every time
    /// (a fixed seed), so every player sees the same verge.
    ///
    /// Put it on an object at the middle of the grass and set its size. It
    /// rebuilds whenever the scene opens, in the Editor too; the plants are
    /// never saved into the scene. Every plant of one colour shares one
    /// mesh, so the lot draws in a handful of calls.
    /// </summary>
    [ExecuteAlways]
    public sealed class Flora : MonoBehaviour
    {
        [Tooltip("The area to scatter over, in metres, centred on this object.")]
        public Vector2 size = new Vector2(100f, 100f);
        [Tooltip("Clumps of several plants together.")]
        public int clusters = 90;
        [Tooltip("Plants on their own between the clumps.")]
        public int loners = 160;
        [Tooltip("Change for a different scatter.")]
        public int seed = 1;
        [Tooltip("How far plants keep from streets, lots and props, in metres.")]
        public float clearance = 0.5f;
        [Tooltip("A plain lit material; each colour gets a copy.")]
        public Material material;

        static readonly Color[] GrassGreens =
        {
            new Color(0.33f, 0.5f, 0.24f), new Color(0.42f, 0.58f, 0.27f), new Color(0.5f, 0.62f, 0.3f),
        };
        static readonly Color[] Petals =
        {
            new Color(0.97f, 0.95f, 0.88f), // daisy white
            new Color(0.98f, 0.82f, 0.3f),  // buttercup
            new Color(0.72f, 0.6f, 0.9f),   // lavender
            new Color(0.95f, 0.6f, 0.7f),   // pink clover
            new Color(0.5f, 0.66f, 0.95f),  // cornflower
        };
        static readonly Color Stem = new Color(0.36f, 0.52f, 0.25f);
        static readonly Color FlowerHeart = new Color(0.95f, 0.75f, 0.25f);
        static readonly Color Shrub = new Color(0.28f, 0.45f, 0.24f);
        static readonly Color ShrubLight = new Color(0.36f, 0.54f, 0.28f);
        static readonly Color Stone = new Color(0.62f, 0.61f, 0.58f);
        static readonly Color StoneDark = new Color(0.5f, 0.5f, 0.48f);

        // Everything a plant must keep off, worked out once per build.
        readonly List<Rect> boxes = new List<Rect>();                      // world XZ, axis-aligned
        readonly List<(Transform t, Rect local)> lots = new List<(Transform, Rect)>(); // in their marker's space
        readonly Dictionary<Color, List<CombineInstance>> parts = new Dictionary<Color, List<CombineInstance>>();
        readonly List<Object> made = new List<Object>();
        Mesh cube;
        System.Random rng;

        // Not in OnEnable: that runs while the scene is still loading, before
        // its other objects can be looked through.
        void Start()
        {
            if (Application.isPlaying) Build();
        }

        void OnEnable()
        {
            // In the Editor: when the scene opens and after scripts reload.
            if (!Application.isPlaying) BuildSoon();
        }

        void OnDisable() => Clear();

        void OnValidate()
        {
            // After an edit in the Inspector. Objects can't be made during OnValidate, so later.
            if (!Application.isPlaying) BuildLater();
        }

        void BuildSoon()
        {
            if (gameObject.scene.isLoaded) Build();
            else BuildLater();
        }

        void BuildLater()
        {
#if UNITY_EDITOR
            // Once the Editor is free to change objects and the scene has loaded.
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled && !Application.isPlaying && gameObject.scene.isLoaded) Build();
            };
#endif
        }

        [ContextMenu("Rebuild")]
        public void Build()
        {
            Clear();
            if (material == null) return;
            rng = new System.Random(seed);
            cube = MakeCube();
            FindObstacles();

            for (var c = 0; c < clusters; c++)
            {
                if (!TryFreeSpot(out var middle)) continue;
                // A clump is mostly one kind, so a patch of buttercups reads as a patch.
                var kind = PickKind();
                var petal = Petals[rng.Next(Petals.Length)];
                var count = 3 + rng.Next(7);
                for (var i = 0; i < count; i++)
                {
                    var angle = Range(0f, Mathf.PI * 2f);
                    var r = Mathf.Sqrt(Range(0f, 1f)) * 2.4f;
                    var at = middle + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r);
                    if (!Free(at)) continue;
                    Plant(rng.NextDouble() < 0.75 ? kind : PickKind(), at, petal);
                }
            }
            for (var i = 0; i < loners; i++)
                if (TryFreeSpot(out var at))
                    Plant(PickKind(), at, Petals[rng.Next(Petals.Length)]);

            Combine();
        }

        void Clear()
        {
            foreach (var o in made)
                if (o != null)
                {
                    if (Application.isPlaying) Destroy(o);
                    else DestroyImmediate(o);
                }
            made.Clear();
            // Any left from before a script reload, when the list was lost.
            for (var i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if ((child.hideFlags & HideFlags.DontSave) == 0) continue;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
            parts.Clear();
            boxes.Clear();
            lots.Clear();
        }

        enum Kind { Tuft, Flowers, Shrub, Stone }

        Kind PickKind()
        {
            var roll = rng.NextDouble();
            return roll < 0.5 ? Kind.Tuft : roll < 0.8 ? Kind.Flowers : roll < 0.9 ? Kind.Shrub : Kind.Stone;
        }

        void Plant(Kind kind, Vector3 at, Color petal)
        {
            var turn = Quaternion.Euler(0f, Range(0f, 360f), 0f);
            switch (kind)
            {
                case Kind.Tuft:
                {
                    // A few long blades leaning out from one root.
                    var green = GrassGreens[rng.Next(GrassGreens.Length)];
                    var blades = 4 + rng.Next(4);
                    for (var i = 0; i < blades; i++)
                    {
                        var h = Range(0.3f, 0.55f);
                        var lean = Quaternion.Euler(Range(-22f, 22f), Range(0f, 360f), Range(-22f, 22f));
                        var foot = at + turn * new Vector3(Range(-0.1f, 0.1f), 0f, Range(-0.1f, 0.1f));
                        Add(green, foot, lean, new Vector3(0.045f, h, 0.03f));
                    }
                    break;
                }
                case Kind.Flowers:
                {
                    var stems = 3 + rng.Next(4);
                    for (var i = 0; i < stems; i++)
                    {
                        var h = Range(0.24f, 0.42f);
                        var tilt = Quaternion.Euler(Range(-10f, 10f), 0f, Range(-10f, 10f));
                        var foot = at + turn * new Vector3(Range(-0.22f, 0.22f), 0f, Range(-0.22f, 0.22f));
                        Add(Stem, foot, tilt, new Vector3(0.02f, h, 0.02f));
                        var head = foot + tilt * (Vector3.up * h);
                        var spin = Quaternion.Euler(0f, Range(0f, 90f), 0f);
                        Add(petal, head - Vector3.up * 0.02f, spin, new Vector3(0.14f, 0.04f, 0.14f));
                        if (petal.r > 0.9f && petal.b > 0.8f) // a yellow heart on the white daisies
                            Add(FlowerHeart, head + Vector3.up * 0.012f, spin, new Vector3(0.055f, 0.014f, 0.055f));
                    }
                    break;
                }
                case Kind.Shrub:
                {
                    var s = Range(0.45f, 0.75f);
                    Add(Shrub, at, turn, new Vector3(s, s * 0.7f, s * 0.9f));
                    Add(ShrubLight, at + turn * new Vector3(s * 0.2f, s * 0.35f, -s * 0.1f),
                        turn * Quaternion.Euler(0f, 35f, 0f), new Vector3(s * 0.7f, s * 0.55f, s * 0.7f));
                    break;
                }
                case Kind.Stone:
                {
                    var s = Range(0.18f, 0.4f);
                    var tilt = turn * Quaternion.Euler(Range(-8f, 8f), 0f, Range(-8f, 8f));
                    Add(rng.NextDouble() < 0.5 ? Stone : StoneDark, at - Vector3.up * 0.03f, tilt,
                        new Vector3(s, s * 0.45f, s * 0.75f));
                    break;
                }
            }
        }

        // A box with its base on foot (world space), turned by rotation about its foot.
        void Add(Color color, Vector3 foot, Quaternion rotation, Vector3 scale)
        {
            if (!parts.TryGetValue(color, out var list)) parts[color] = list = new List<CombineInstance>();
            var centre = foot + rotation * (Vector3.up * (scale.y * 0.5f));
            var world = Matrix4x4.TRS(centre, rotation, scale);
            list.Add(new CombineInstance { mesh = cube, transform = transform.worldToLocalMatrix * world });
        }

        void Combine()
        {
            var i = 0;
            foreach (var pair in parts)
            {
                var mesh = new Mesh { name = $"Flora {i}", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject($"Flora {i++}") { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                var m = new Material(material) { name = "Flora", hideFlags = HideFlags.DontSave };
                m.SetColor("_BaseColor", pair.Key);
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.On;
                made.Add(go);
                made.Add(mesh);
                made.Add(m);
            }
            if (cube != null) made.Add(cube);
        }

        void FindObstacles()
        {
            var scene = gameObject.scene;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                if (r.transform.IsChildOf(transform)) continue;
                var b = r.bounds;
                // The ground itself: anything flat and huge that we stand on.
                if (b.size.x > size.x * 0.9f && b.size.z > size.y * 0.9f) continue;
                boxes.Add(Rect.MinMaxRect(b.min.x - clearance, b.min.z - clearance, b.max.x + clearance, b.max.z + clearance));
            }
            foreach (var plot in NeighborhoodMap.FindAll<PlotMarker>(scene))
            {
                var lot = plot.LotLocal;
                lot.xMin -= clearance; lot.yMin -= clearance; lot.xMax += clearance; lot.yMax += clearance;
                lots.Add((plot.transform, lot));
            }
            foreach (var building in NeighborhoodMap.FindAll<BuildingMarker>(scene))
            {
                // Its walls, and room in front of the door.
                var s = building.size;
                lots.Add((building.transform, new Rect(-s.x * 0.5f - 1f, -s.y - 1f, s.x + 2f, s.y + 4f)));
            }
            foreach (var shop in NeighborhoodMap.FindAll<ShopMarker>(scene))
                lots.Add((shop.transform, new Rect(-2.5f, -2.5f, 5f, 5f)));
            foreach (var solid in NeighborhoodMap.FindAll<SolidProp>(scene))
            {
                var c = solid.CenterWorld;
                var reach = (solid.shape == SolidProp.Shape.Circle ? solid.radius : solid.size.magnitude * 0.5f) + clearance;
                boxes.Add(Rect.MinMaxRect(c.x - reach, c.z - reach, c.x + reach, c.z + reach));
            }
        }

        bool TryFreeSpot(out Vector3 at)
        {
            for (var tries = 0; tries < 30; tries++)
            {
                at = transform.position + new Vector3(Range(-0.5f, 0.5f) * size.x, 0f, Range(-0.5f, 0.5f) * size.y);
                if (Free(at)) return true;
            }
            at = default;
            return false;
        }

        bool Free(Vector3 at)
        {
            var local = at - transform.position;
            if (Mathf.Abs(local.x) > size.x * 0.5f || Mathf.Abs(local.z) > size.y * 0.5f) return false;
            var p = new Vector2(at.x, at.z);
            foreach (var b in boxes)
                if (b.Contains(p)) return false;
            foreach (var (t, rect) in lots)
            {
                var l = t.InverseTransformPoint(at);
                if (rect.Contains(new Vector2(l.x, l.z))) return false;
            }
            return true;
        }

        float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static Mesh MakeCube()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            mesh.hideFlags = HideFlags.DontSave;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
            return mesh;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.9f, 0.4f, 0.8f);
            Gizmos.DrawWireCube(transform.position, new Vector3(size.x, 0.1f, size.y));
        }
    }
}
