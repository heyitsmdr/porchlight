using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// A model of each item type on its own, for showing the item up close,
    /// such as in its details window. Items placed in the world use the
    /// same shapes they have there (a garden box is the box on a plot).
    /// Placeholder shapes until items have art; a type with no model yet
    /// gets a plain crate.
    /// </summary>
    public static class ItemModels
    {
        static readonly Color TomatoRed = new Color(0.85f, 0.15f, 0.1f);
        static readonly Color LeafGreen = new Color(0.25f, 0.55f, 0.2f);
        static readonly Color SeedCream = new Color(0.93f, 0.86f, 0.66f);
        static readonly Color Crate = new Color(0.72f, 0.56f, 0.38f);
        static readonly Color CrateDark = new Color(0.55f, 0.4f, 0.26f);

        /// <summary>Builds the model for <paramref name="typeId"/> under <paramref name="parent"/>, resting on its origin.</summary>
        public static GameObject Build(string typeId, Transform parent)
        {
            var root = new GameObject(typeId);
            root.transform.SetParent(parent, false);
            var t = root.transform;
            switch (typeId)
            {
                case "garden_box":
                    TileView.Model(t);
                    break;
                case "tomato":
                    Tomato(t);
                    break;
                case "tomato_seed":
                    Seeds(t);
                    break;
                default:
                    Shapes.Box(t, "Crate", Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f), Crate);
                    Shapes.Box(t, "Band", new Vector3(0f, 0.2f, 0f), new Vector3(0.51f, 0.08f, 0.51f), CrateDark);
                    break;
            }
            return root;
        }

        static void Tomato(Transform t)
        {
            const float r = 0.04f; // about the size of a real one
            Ball(t, "Tomato", new Vector3(0f, r * 0.85f, 0f), new Vector3(2f * r, 1.7f * r, 2f * r), TomatoRed);
            // A star of leaves on top, and a short stem.
            for (var i = 0; i < 5; i++)
            {
                var leaf = Shapes.Box(t, "Leaf", Vector3.zero, new Vector3(0.008f, 0.003f, 0.03f), LeafGreen);
                leaf.transform.localRotation = Quaternion.Euler(-12f, i * 72f, 0f);
                leaf.transform.localPosition = new Vector3(0f, r * 1.68f, 0f) + leaf.transform.localRotation * new Vector3(0f, 0f, 0.012f);
            }
            var stem = Shapes.Box(t, "Stem", new Vector3(0f, r * 1.66f, 0f), new Vector3(0.005f, 0.014f, 0.005f), LeafGreen);
            stem.transform.localRotation = Quaternion.Euler(0f, 0f, 8f);
        }

        // A few flat, pale seeds lying together.
        static void Seeds(Transform t)
        {
            var size = new Vector3(0.005f, 0.0016f, 0.0036f);
            Seed(t, new Vector3(0f, 0f, 0f), 10f, size);
            Seed(t, new Vector3(0.005f, 0f, 0.003f), 70f, size);
            Seed(t, new Vector3(-0.004f, 0f, 0.004f), 140f, size);
            Seed(t, new Vector3(0.001f, 0.0012f, 0.0015f), 35f, size * 0.95f);
        }

        static void Seed(Transform t, Vector3 at, float yaw, Vector3 size)
        {
            var seed = Ball(t, "Seed", at + Vector3.up * size.y * 0.5f, size, SeedCream);
            seed.transform.localRotation = Quaternion.Euler(4f, yaw, 0f);
        }

        static GameObject Ball(Transform parent, string name, Vector3 center, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            Shapes.SetColor(go.GetComponent<Renderer>(), color);
            return go;
        }
    }
}
