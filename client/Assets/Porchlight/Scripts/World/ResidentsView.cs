using System.Collections.Generic;
using Porchlight.Client.Animation;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws the other players who are online, moving them smoothly towards
    /// the positions the server reports, and playing the emotes they send
    /// (a jump). Their characters walk by themselves as they move (see
    /// CharacterAnimator). The signed-in player's own character is driven
    /// locally instead (see LocalPlayerSync).
    /// </summary>
    public sealed class ResidentsView : MonoBehaviour
    {
        const float FollowSharpness = 12f;

        NeighborhoodClient client;
        readonly Dictionary<string, Avatar> avatars = new Dictionary<string, Avatar>();

        sealed class Avatar
        {
            public GameObject Root;
            public CharacterView Character;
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
            client.PlayerEmoted += OnEmoted;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.PlayerJoined -= OnJoined;
            client.PlayerLeft -= OnLeft;
            client.PlayerMoved -= OnMoved;
            client.PlayerEmoted -= OnEmoted;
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
            var character = CharacterView.Create(root.transform);
            Label.Create(root.transform, Vector3.up * 2.1f, 0.05f).text = player.Name;

            var a = new Avatar
            {
                Root = root,
                Character = character,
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

        void OnEmoted(PlayerEmoted emoted)
        {
            // An emote this client doesn't know (from a newer client) is skipped.
            if (avatars.TryGetValue(emoted.PlayerId, out var a)) a.Character.Play(CharacterActions.Find(emoted.Name));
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
