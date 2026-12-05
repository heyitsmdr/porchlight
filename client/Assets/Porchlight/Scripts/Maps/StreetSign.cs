using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// A sign showing a street's name. Names belong to each neighborhood, not
    /// the map, so the text set in the scene is only a placeholder: the
    /// client writes the neighborhood's name for the street when the map loads.
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public sealed class StreetSign : MonoBehaviour
    {
        [Tooltip("The street's ID, from the NeighborhoodMap's street list.")]
        public int street = 1;

        public void SetName(string name) => GetComponent<TextMesh>().text = name;
    }
}
