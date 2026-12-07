using System.Collections.Generic;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using Porchlight.Client.UI;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws the neighborhood's NPC shops as placeholder market stalls, with a
    /// ring on the ground showing how close to stand to trade.
    /// </summary>
    public sealed class ShopsView : MonoBehaviour
    {
        static readonly Color Counter = new Color(0.55f, 0.38f, 0.22f);
        static readonly Color Awning = new Color(0.85f, 0.3f, 0.28f);
        static readonly Color Crates = new Color(0.8f, 0.25f, 0.2f);
        static readonly Color Ring = new Color(0.9f, 0.85f, 0.55f);

        NeighborhoodClient client;
        readonly List<GameObject> stalls = new List<GameObject>();

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
        }

        void OnDestroy()
        {
            if (client != null) client.WelcomeReceived -= OnWelcome;
        }

        void OnWelcome(Welcome welcome)
        {
            foreach (var s in stalls) Destroy(s);
            stalls.Clear();
            foreach (var shop in welcome.Shops) stalls.Add(Build(shop));
        }

        GameObject Build(Shop shop)
        {
            var root = new GameObject(shop.Name);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(shop.X, 0f, shop.Z);
            // The stall faces west, back along the street.
            Shapes.Box(root.transform, "Counter", new Vector3(0.6f, 0f, 0f), new Vector3(0.8f, 1f, 2.4f), Counter);
            Shapes.Box(root.transform, "Crates", new Vector3(0.6f, 1f, 0f), new Vector3(0.6f, 0.25f, 2f), Crates);
            Shapes.Box(root.transform, "Post N", new Vector3(1f, 0f, 1.1f), new Vector3(0.1f, 2.4f, 0.1f), Counter);
            Shapes.Box(root.transform, "Post S", new Vector3(1f, 0f, -1.1f), new Vector3(0.1f, 2.4f, 0.1f), Counter);
            var awning = Shapes.Box(root.transform, "Awning", new Vector3(0.5f, 2.3f, 0f), new Vector3(1.6f, 0.1f, 2.8f), Awning);
            awning.transform.localRotation = Quaternion.Euler(0f, 0f, -12f);
            Nameplates.Add(root.transform, new Vector3(0.5f, 2.7f, 0f), shop.Name, "npc");

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Reach";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            ring.transform.localScale = new Vector3(shop.Reach * 2f, 0.01f, shop.Reach * 2f);
            Shapes.SetColor(ring.GetComponent<Renderer>(), Ring * 0.8f);
            return root;
        }
    }
}
