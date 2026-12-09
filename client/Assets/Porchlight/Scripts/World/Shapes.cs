using Porchlight.Protocol;
using UnityEngine;
using Rect = Porchlight.Protocol.Rect;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Placeholder geometry helpers, until there is art.
    /// </summary>
    public static class Shapes
    {
        static MaterialPropertyBlock props;

        /// <summary>A box with its base resting on <paramref name="baseCenter"/>.</summary>
        public static GameObject Box(Transform parent, string name, Vector3 baseCenter, Vector3 size, Color color, bool collider = false)
        {
            var go = Primitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = baseCenter + Vector3.up * (size.y * 0.5f);
            go.transform.localScale = size;
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            SetColor(go.GetComponent<Renderer>(), color);
            return go;
        }

        /// <summary>
        /// GameObject.CreatePrimitive with <see cref="Art.Plain"/> as its
        /// material. Use this, not CreatePrimitive, for anything drawn:
        /// CreatePrimitive's own material is URP's default in the Editor but
        /// the built-in pipeline's in a player build, which draws magenta.
        /// </summary>
        public static GameObject Primitive(PrimitiveType type)
        {
            var go = GameObject.CreatePrimitive(type);
            go.GetComponent<Renderer>().sharedMaterial = Art.Plain();
            return go;
        }

        /// <summary>A flat slab covering a server rectangle, its top at <paramref name="top"/>.</summary>
        public static GameObject Slab(Transform parent, string name, Rect rect, float top, float thickness, Color color)
        {
            var center = new Vector3(rect.X + rect.Width * 0.5f, top - thickness, rect.Z + rect.Depth * 0.5f);
            return Box(parent, name, center, new Vector3(rect.Width, thickness, rect.Depth), color);
        }

        public static void SetColor(Renderer r, Color c)
        {
            props ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(props);
            props.SetColor("_BaseColor", c);
            r.SetPropertyBlock(props);
        }
    }
}
