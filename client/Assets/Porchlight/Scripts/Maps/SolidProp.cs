using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// Makes a prop in a map scene solid, so characters can't walk through
    /// it: a street lamp, a shop's stand. The map export writes its shape
    /// into maps/&lt;name&gt;.json, and the server keeps everyone out of it.
    /// Houses and mailboxes don't need one; the server makes theirs from
    /// each plot. The shape lies flat on the ground and turns with the
    /// object (only its turn about Y counts).
    /// </summary>
    public sealed class SolidProp : MonoBehaviour
    {
        public enum Shape { Circle, Box }

        public Shape shape = Shape.Circle;
        [Tooltip("Circle: its radius in metres.")]
        public float radius = 0.3f;
        [Tooltip("Box: its width (across, the object's X) and depth (along its Z), in metres.")]
        public Vector2 size = Vector2.one;
        [Tooltip("Where the shape's centre sits from the object's origin, on the ground: X and Z.")]
        public Vector2 offset;

        /// <summary>The shape's centre on the ground, in world space.</summary>
        public Vector3 CenterWorld => transform.TransformPoint(new Vector3(offset.x, 0f, offset.y));

        /// <summary>The way the box faces, in degrees clockwise from +Z.</summary>
        public float Heading => transform.eulerAngles.y;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.95f, 0.3f, 0.3f, 0.9f);
            var c = CenterWorld;
            if (shape == Shape.Circle)
            {
#if UNITY_EDITOR
                UnityEditor.Handles.color = Gizmos.color;
                UnityEditor.Handles.DrawWireDisc(c, Vector3.up, radius);
#endif
                return;
            }
            Gizmos.matrix = Matrix4x4.TRS(c, Quaternion.Euler(0f, Heading, 0f), Vector3.one);
            Gizmos.DrawWireCube(Vector3.up * 0.05f, new Vector3(size.x, 0.1f, size.y));
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
