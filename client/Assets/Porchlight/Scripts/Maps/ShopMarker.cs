using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// Where an NPC shop stands on a neighborhood map. The ID says which
    /// shop it is (the server decides what it trades); the server keeps its
    /// trading reach around this spot.
    /// </summary>
    public sealed class ShopMarker : MonoBehaviour
    {
        [Tooltip("Which shop: for now only \"produce-stand\".")]
        public string shopId = "produce-stand";

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.9f, 0.5f, 0.3f);
            Gizmos.DrawWireSphere(transform.position, 0.5f);
#if UNITY_EDITOR
            UnityEditor.Handles.Label(transform.position + Vector3.up * 1.5f, $"Shop: {shopId}");
#endif
        }
    }
}
