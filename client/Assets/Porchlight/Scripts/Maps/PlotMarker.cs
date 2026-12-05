using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// One plot on a neighborhood map, and its address. At run time the
    /// client builds whoever lives here (their house, garden and mailbox)
    /// on this marker, from what the server says about the address.
    ///
    /// The marker's origin is the middle of the house's front wall, on the
    /// ground, and its blue arrow (+Z) points out of the front door toward
    /// the street. Move or turn it freely: the address is what ties it to
    /// the people who live there. Leave room for the outline the gizmo
    /// draws, since that is what gets built: the house outline is the
    /// biggest house the plot allows, so it has room whatever size the
    /// owner's house grows to.
    ///
    /// Put scenery that belongs to the plot (its lawn, front path, fence)
    /// under the marker so it moves with it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlotMarker : MonoBehaviour
    {
        /// <summary>Where the mailbox stands, from the marker: left of the path, near the street.</summary>
        public static readonly Vector3 MailboxLocal = new Vector3(-0.9f, 0f, 1.2f);
        const float GizmoWallHeight = 2.4f;
        const float LotSidePad = 2f;
        const float LotBackStrip = 1f;

        [Header("Address")]
        [Tooltip("The street's ID, from the NeighborhoodMap's street list.")]
        public int street = 1;
        [Tooltip("The house number. Unique on its street. Never renumber a plot once someone lives there.")]
        public int house = 1;

        [Header("Room for what is built here")]
        [Tooltip("The biggest house the plot has room for (XL is a mansion). Players need a plot that allows a size before they can have a house that big. Lowering it stops the server if a house here is already bigger.")]
        public HouseSize maxHouse = HouseSize.M;
        [Tooltip("The garden in tiles (1 m each): across, and back from the house. Changing it moves or drops crops in neighborhoods already on this map.")]
        public Vector2Int gardenSize = new Vector2Int(8, 6);
        [Tooltip("The gap between the back of the house and the garden.")]
        public float gardenGap = 1.5f;
        [Tooltip("How far the front yard reaches from the house toward the street. The door spot is halfway along it.")]
        public float frontYard = 2f;

        /// <summary>The room kept for the house: the footprint of the biggest house allowed.</summary>
        public Vector2 HouseRoom => HouseSizes.Footprint(maxHouse);

        /// <summary>Where the owner appears and uses their door, mailbox and storage, from the marker.</summary>
        public Vector3 DoorLocal => new Vector3(0f, 0f, frontYard * 0.5f);

        public Vector3 DoorWorld => transform.TransformPoint(DoorLocal);
        public Vector3 MailboxWorld => transform.TransformPoint(MailboxLocal);

        /// <summary>The way the house faces, in degrees clockwise from +Z.</summary>
        public float Heading => transform.eulerAngles.y;

        /// <summary>The centre of a garden tile on the ground, from the marker. Tile y runs away from the house.</summary>
        public Vector3 GardenTileLocal(int x, int y) =>
            new Vector3(-gardenSize.x * 0.5f + x + 0.5f, 0f, -(HouseRoom.y + gardenGap) - (y + 0.5f));

        /// <summary>The plot's whole footprint from the marker: x and z of its minimum corner, width and depth.</summary>
        public UnityEngine.Rect LotLocal
        {
            get
            {
                var room = HouseRoom;
                var width = Mathf.Max(room.x, gardenSize.x) + 2f * LotSidePad;
                var back = room.y + gardenGap + gardenSize.y + LotBackStrip;
                return new UnityEngine.Rect(-width * 0.5f, -back, width, back + frontYard);
            }
        }

        void OnDrawGizmos() => Draw(false);
        void OnDrawGizmosSelected() => Draw(true);

        void Draw(bool selected)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            var lot = LotLocal;
            Gizmos.color = selected ? new Color(1f, 0.9f, 0.3f) : new Color(1f, 0.9f, 0.3f, 0.5f);
            Gizmos.DrawWireCube(new Vector3(lot.center.x, 0.02f, lot.center.y), new Vector3(lot.width, 0f, lot.height));

            // The biggest house allowed, and inside it the small house everyone starts with.
            var room = HouseRoom;
            Gizmos.color = new Color(0.95f, 0.75f, 0.55f, selected ? 0.9f : 0.5f);
            Gizmos.DrawWireCube(new Vector3(0f, GizmoWallHeight * 0.5f, -room.y * 0.5f),
                new Vector3(room.x, GizmoWallHeight, room.y));
            if (maxHouse != HouseSize.S)
            {
                var start = HouseSizes.Footprint(HouseSize.S);
                Gizmos.color = new Color(0.95f, 0.75f, 0.55f, selected ? 0.45f : 0.25f);
                Gizmos.DrawWireCube(new Vector3(0f, 0.02f, -start.y * 0.5f), new Vector3(start.x, 0f, start.y));
            }

            Gizmos.color = new Color(0.55f, 0.4f, 0.25f, selected ? 0.9f : 0.5f);
            var g0 = new Vector3(-gardenSize.x * 0.5f, 0.02f, -(room.y + gardenGap));
            for (var x = 0; x <= gardenSize.x; x++)
                Gizmos.DrawLine(g0 + Vector3.right * x, g0 + Vector3.right * x + Vector3.back * gardenSize.y);
            for (var y = 0; y <= gardenSize.y; y++)
                Gizmos.DrawLine(g0 + Vector3.back * y, g0 + Vector3.back * y + Vector3.right * gardenSize.x);

            Gizmos.color = new Color(0.3f, 0.9f, 0.4f);
            Gizmos.DrawSphere(DoorLocal + Vector3.up * 0.1f, 0.2f);
            Gizmos.DrawLine(DoorLocal + Vector3.up * 0.1f, DoorLocal + Vector3.up * 0.1f + Vector3.forward * 0.8f);
            Gizmos.color = new Color(0.4f, 0.55f, 0.9f);
            Gizmos.DrawCube(MailboxLocal + Vector3.up * 0.6f, new Vector3(0.25f, 1.2f, 0.25f));
            Gizmos.matrix = Matrix4x4.identity;
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.TransformPoint(new Vector3(0f, GizmoWallHeight + 0.8f, -room.y * 0.5f)),
                $"House {house}, street {street}\nHouses up to {maxHouse}");
#endif
        }
    }
}
