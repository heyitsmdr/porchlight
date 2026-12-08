using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// A town building on a neighborhood map that anyone can walk into,
    /// such as the post office. The ID says which building it is; the
    /// server names it and decides what happens inside. At run time the
    /// client builds the building on this marker (see BuildingView).
    ///
    /// Like a <see cref="PlotMarker"/>, the marker's origin is the middle
    /// of the front wall, on the ground, and its blue arrow (+Z) points out
    /// of the front door. The building runs back from there. Leave room in
    /// front of the door: players stand on the door spot to go in.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildingMarker : MonoBehaviour
    {
        /// <summary>How far in front of the front wall the door spot is.</summary>
        public const float DoorSpotDistance = 1f;

        [Tooltip("Which building: for now only \"post-office\". Each ID once per map.")]
        public string buildingId = "post-office";

        [Tooltip("The building's footprint in metres: across the front, and back from the front wall. Characters can't walk through it.")]
        public Vector2 size = new Vector2(10f, 8f);

        /// <summary>Where players stand to go in and come back out, from the marker.</summary>
        public Vector3 DoorLocal => new Vector3(0f, 0f, DoorSpotDistance);

        public Vector3 DoorWorld => transform.TransformPoint(DoorLocal);

        /// <summary>The way the front faces, in degrees clockwise from +Z.</summary>
        public float Heading => transform.eulerAngles.y;

        void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.55f, 0.75f, 1f, 0.9f);
            Gizmos.DrawWireCube(new Vector3(0f, 1.5f, -size.y * 0.5f), new Vector3(size.x, 3f, size.y));
            Gizmos.color = new Color(0.3f, 0.9f, 0.4f);
            Gizmos.DrawSphere(DoorLocal + Vector3.up * 0.1f, 0.2f);
            Gizmos.DrawLine(DoorLocal + Vector3.up * 0.1f, DoorLocal + Vector3.up * 0.1f + Vector3.forward * 0.8f);
            Gizmos.matrix = Matrix4x4.identity;
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.TransformPoint(new Vector3(0f, 3.8f, -size.y * 0.5f)), $"Building: {buildingId}");
#endif
        }
    }
}
