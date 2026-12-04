using System.Collections.Generic;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws the other players who are online, moving them smoothly towards
    /// the positions the server reports. The signed-in player's own
    /// character is driven locally instead (see LocalPlayerSync).
    /// </summary>
    public sealed class ResidentsView : MonoBehaviour
    {
        static readonly Color AvatarColor = new Color(0.45f, 0.7f, 0.95f);
        const float FollowSharpness = 12f;

        NeighborhoodClient client;
        readonly Dictionary<string, Avatar> avatars = new Dictionary<string, Avatar>();

        sealed class Avatar
        {
            public GameObject Root;
            public Vector3 Target;
            public Quaternion Facing;
        }

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.PlayerJoined += OnJoined;
            client.PlayerLeft += OnLeft;
            client.PlayerMoved += OnMoved;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.PlayerJoined -= OnJoined;
            client.PlayerLeft -= OnLeft;
            client.PlayerMoved -= OnMoved;
        }

        void OnWelcome(Welcome welcome)
        {
            foreach (var a in avatars.Values) Destroy(a.Root);
            avatars.Clear();
            foreach (var p in welcome.Players) OnJoined(p);
        }

        void OnJoined(Player player)
        {
            if (player.Id == client.PlayerId) return;
            OnLeft(player.Id); // replace any stale one

            var root = new GameObject($"Neighbor {player.Name}");
            root.transform.SetParent(transform, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Destroy(body.GetComponent<Collider>()); // don't block clicks on tiles
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up * 0.9f;
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            Shapes.SetColor(body.GetComponent<Renderer>(), AvatarColor);
            Shapes.Box(root.transform, "Nose", new Vector3(0f, 1.3f, 0.3f), new Vector3(0.15f, 0.15f, 0.2f), AvatarColor * 0.7f);
            Label.Create(root.transform, Vector3.up * 2.1f, 0.05f).text = player.Name;

            var a = new Avatar
            {
                Root = root,
                Target = new Vector3(player.X, 0f, player.Z),
                Facing = Quaternion.Euler(0f, player.Heading, 0f),
            };
            root.transform.SetPositionAndRotation(a.Target, a.Facing);
            avatars[player.Id] = a;
        }

        void OnLeft(string playerId)
        {
            if (avatars.Remove(playerId, out var a)) Destroy(a.Root);
        }

        void OnMoved(PlayerMoved moved)
        {
            if (!avatars.TryGetValue(moved.PlayerId, out var a)) return;
            a.Target = new Vector3(moved.X, 0f, moved.Z);
            a.Facing = Quaternion.Euler(0f, moved.Heading, 0f);
        }

        void Update()
        {
            var t = 1f - Mathf.Exp(-FollowSharpness * Time.deltaTime);
            foreach (var a in avatars.Values)
            {
                var tr = a.Root.transform;
                tr.SetPositionAndRotation(Vector3.Lerp(tr.position, a.Target, t), Quaternion.Slerp(tr.rotation, a.Facing, t));
            }
        }
    }
}
