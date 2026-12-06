using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Marks the invisible collider over a plot's lot, so pointing at the
    /// ground finds the plot and, from the hit point, the cell.
    /// </summary>
    public sealed class PlotGround : MonoBehaviour
    {
        public PlotView Plot;

        /// <summary>The cell under a world point, if it is on the lot.</summary>
        public bool TryCell(Vector3 world, out Vector2Int cell) =>
            Plot.Marker.TryCellAt(Plot.Marker.transform.InverseTransformPoint(world), out cell);
    }
}
