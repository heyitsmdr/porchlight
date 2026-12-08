using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// One plot on a neighborhood map, and its address. At run time the
    /// client builds whoever lives here (their house, soil and mailbox) on
    /// this marker, from what the server says about the address.
    ///
    /// The whole plot is a grid of 1 m cells. Cell x runs across the plot
    /// from the house's left as you look out of its front door (the marker's
    /// -X); cell y runs from the street back. The house's front wall is <see cref="frontYard"/>
    /// rows back, centred across the plot, and the front walk runs from the
    /// street to the door through the two middle columns. Keep in step with
    /// maps.Plot on the server.
    ///
    /// The marker's origin is the middle of the house's front wall, on the
    /// ground, and its blue arrow (+Z) points out of the front door toward
    /// the street. Move or turn it freely: the address is what ties it to
    /// the people who live there. Leave room for the lot the gizmo draws.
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

        [Header("Address")]
        [Tooltip("The street's ID, from the NeighborhoodMap's street list.")]
        public int street = 1;
        [Tooltip("The house number. Unique on its street. Never renumber a plot once someone lives there.")]
        public int house = 1;

        [Header("The plot's grid (1 m cells)")]
        [Tooltip("The biggest house the plot has room for (XL is a mansion). Players need a plot that allows a size before they can have a house that big. Lowering it stops the server if a house here is already bigger.")]
        public HouseSize maxHouse = HouseSize.M;
        [Tooltip("The lot in cells: across (even, so the house and walk sit centred), and from the street back. Making it smaller drops soil and crops that end up off it.")]
        public Vector2Int lotSize = new Vector2Int(12, 14);
        [Tooltip("Rows of cells between the street edge of the lot and the house. The door spot is halfway along it.")]
        public int frontYard = 2;
        [Tooltip("The soil bed a new plot starts with, in cells: x, y of its first cell, then width and depth. Zero width or depth for none (players place their own garden boxes).")]
        public RectInt startingSoil = new RectInt(0, 0, 0, 0);

        /// <summary>The room kept for the house: the footprint of the biggest house allowed.</summary>
        public Vector2 HouseRoom => HouseSizes.Footprint(maxHouse);

        /// <summary>Where the owner appears and uses their door, mailbox and storage, from the marker.</summary>
        public Vector3 DoorLocal => new Vector3(0f, 0f, frontYard * 0.5f);

        public Vector3 DoorWorld => transform.TransformPoint(DoorLocal);
        public Vector3 MailboxWorld => transform.TransformPoint(MailboxLocal);

        /// <summary>The way the house faces, in degrees clockwise from +Z.</summary>
        public float Heading => transform.eulerAngles.y;

        /// <summary>The centre of a cell on the ground, from the marker.</summary>
        public Vector3 CellLocal(int x, int y) =>
            new Vector3(-lotSize.x * 0.5f + x + 0.5f, 0f, frontYard - (y + 0.5f));

        /// <summary>The cell under a point given from the marker, if it is on the lot.</summary>
        public bool TryCellAt(Vector3 local, out Vector2Int cell)
        {
            cell = new Vector2Int(Mathf.FloorToInt(local.x + lotSize.x * 0.5f), Mathf.FloorToInt(frontYard - local.z));
            return cell.x >= 0 && cell.y >= 0 && cell.x < lotSize.x && cell.y < lotSize.y;
        }

        /// <summary>The cells a house of the given size covers.</summary>
        public RectInt HouseCells(HouseSize size)
        {
            var f = HouseSizes.FootprintCells(size);
            return new RectInt((lotSize.x - f.x) / 2, frontYard, f.x, f.y);
        }

        /// <summary>The front walk from the street to the door, which stays clear.</summary>
        public RectInt WalkCells => new RectInt(lotSize.x / 2 - 1, 0, 2, frontYard);

        /// <summary>Whether nothing can be placed on a cell: it is under a house of the given size, or on the front walk.</summary>
        public bool Blocked(int x, int y, HouseSize houseSize)
        {
            var c = new Vector2Int(x, y);
            return HouseCells(houseSize).Contains(c) || WalkCells.Contains(c);
        }

        /// <summary>The plot's whole footprint from the marker: x and z of its minimum corner, width and depth.</summary>
        public UnityEngine.Rect LotLocal =>
            new UnityEngine.Rect(-lotSize.x * 0.5f, frontYard - lotSize.y, lotSize.x, lotSize.y);

        void OnDrawGizmos() => Draw(false);
        void OnDrawGizmosSelected() => Draw(true);

        void Draw(bool selected)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            var lot = LotLocal;
            var fade = selected ? 1f : 0.5f;

            // The grid: faint cell lines, and the lot's edge.
            Gizmos.color = new Color(1f, 0.9f, 0.3f, 0.18f * fade);
            for (var x = 1; x < lotSize.x; x++)
                Gizmos.DrawLine(new Vector3(lot.xMin + x, 0.02f, lot.yMin), new Vector3(lot.xMin + x, 0.02f, lot.yMax));
            for (var y = 1; y < lotSize.y; y++)
                Gizmos.DrawLine(new Vector3(lot.xMin, 0.02f, lot.yMin + y), new Vector3(lot.xMax, 0.02f, lot.yMin + y));
            Gizmos.color = new Color(1f, 0.9f, 0.3f, fade);
            Gizmos.DrawWireCube(new Vector3(lot.center.x, 0.02f, lot.center.y), new Vector3(lot.width, 0f, lot.height));

            // The biggest house allowed, and inside it the small house everyone starts with.
            Gizmos.color = new Color(0.95f, 0.75f, 0.55f, 0.9f * fade);
            DrawCells(HouseCells(maxHouse), GizmoWallHeight, false);
            if (maxHouse != HouseSize.S)
            {
                Gizmos.color = new Color(0.95f, 0.75f, 0.55f, 0.45f * fade);
                DrawCells(HouseCells(HouseSize.S), 0f, false);
            }

            // The front walk stays clear; the starting soil bed.
            Gizmos.color = new Color(0.8f, 0.8f, 0.8f, 0.35f * fade);
            DrawCells(WalkCells, 0f, true);
            Gizmos.color = new Color(0.45f, 0.3f, 0.18f, 0.6f * fade);
            if (startingSoil.width > 0 && startingSoil.height > 0) DrawCells(startingSoil, 0f, true);

            Gizmos.color = new Color(0.3f, 0.9f, 0.4f);
            Gizmos.DrawSphere(DoorLocal + Vector3.up * 0.1f, 0.2f);
            Gizmos.DrawLine(DoorLocal + Vector3.up * 0.1f, DoorLocal + Vector3.up * 0.1f + Vector3.forward * 0.8f);
            Gizmos.color = new Color(0.4f, 0.55f, 0.9f);
            Gizmos.DrawCube(MailboxLocal + Vector3.up * 0.6f, new Vector3(0.25f, 1.2f, 0.25f));
            Gizmos.matrix = Matrix4x4.identity;
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.TransformPoint(new Vector3(0f, GizmoWallHeight + 0.8f, -HouseRoom.y * 0.5f)),
                $"House {house}, street {street}\nHouses up to {maxHouse}");
#endif
        }

        // Outlines (or fills) a block of cells; with height, as a box standing on them.
        void DrawCells(RectInt cells, float height, bool filled)
        {
            var near = CellLocal(cells.xMin, cells.yMin) + new Vector3(-0.5f, 0f, 0.5f);
            var size = new Vector3(cells.width, height, cells.height);
            var center = near + new Vector3(size.x * 0.5f, height * 0.5f + 0.02f, -size.z * 0.5f);
            if (filled) Gizmos.DrawCube(center, new Vector3(size.x, 0.01f, size.z));
            else Gizmos.DrawWireCube(center, size);
        }
    }
}
