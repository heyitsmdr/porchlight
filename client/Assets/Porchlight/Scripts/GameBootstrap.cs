using Porchlight.Client.Controls;
using Porchlight.Client.Networking;
using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Builds the prototype at runtime from placeholder shapes, so the scene
    /// only needs this component, a camera and a light. Replace pieces with
    /// prefabs as real art arrives.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] string serverUrl = "ws://127.0.0.1:7777/ws";
        [SerializeField] string playerName = "Player";

        void Awake()
        {
            // The world keeps running when the window loses focus (glance mode later).
            Application.runInBackground = true;

            var client = gameObject.AddComponent<NeighborhoodClient>();
            client.Configure(serverUrl, playerName);

            var gestures = gameObject.AddComponent<PointerGestures>();

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.11f, 0f);
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            SetColor(ground, new Color(0.45f, 0.62f, 0.35f));

            var plot = new GameObject("Plot").AddComponent<PlotView>();
            plot.Bind(client);

            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "Player";
            Destroy(player.GetComponent<Collider>()); // don't block clicks on tiles
            player.transform.position = new Vector3(0f, 1f, -5f);
            player.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            SetColor(player, new Color(0.95f, 0.8f, 0.45f));

            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            var overhead = cam.gameObject.AddComponent<OverheadCamera>();
            overhead.Bind(player.transform, gestures);

            player.AddComponent<PlayerMover>().Bind(overhead);

            gameObject.AddComponent<TileInteraction>().Bind(cam, gestures, client);
            gameObject.AddComponent<StatusOverlay>().Bind(client);
        }

        static void SetColor(GameObject go, Color color)
        {
            var r = go.GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            r.SetPropertyBlock(block);
        }
    }
}
