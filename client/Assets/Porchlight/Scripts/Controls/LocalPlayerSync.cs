using Porchlight.Client.Animation;
using Porchlight.Client.Networking;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// Keeps the signed-in player's character in step with the server. The
    /// character moves locally straight away; this sends where it is a few
    /// times a second, places it where the server says on Welcome, and snaps
    /// it back if the server refuses a move. It keeps the character out of
    /// the obstacles the server lists, as the server does (see Solids). Shared actions the character
    /// plays (a jump) go to the server as an Emote, for the neighbours.
    /// </summary>
    public sealed class LocalPlayerSync : MonoBehaviour
    {
        const float SendInterval = 0.1f;
        const float MinDistance = 0.02f;
        const float MinTurn = 2f;
        const float Height = 0f; // the character's origin is at its feet

        NeighborhoodClient client;
        CharacterAnimator animator;
        bool placed;
        float nextSend;
        Vector3 lastSentPos;
        float lastSentHeading;

        /// <summary>While this returns true nothing is sent or corrected: the character is inside a house.</summary>
        public System.Func<bool> Paused;

        public void Bind(NeighborhoodClient neighborhoodClient, CharacterAnimator characterAnimator)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.PlayerMoved += OnMoved;
            animator = characterAnimator;
            if (animator != null) animator.ActionStarted += OnAction;
        }

        void OnDestroy()
        {
            if (animator != null) animator.ActionStarted -= OnAction;
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.PlayerMoved -= OnMoved;
        }

        void OnAction(CharacterAction action)
        {
            if (!action.Shared || client.State != ConnectionState.Connected) return;
            client.Send(new ClientMessage { Emote = new Emote { Name = action.Id } });
        }

        void OnWelcome(Welcome welcome)
        {
            foreach (var p in welcome.Players)
                if (p.Id == welcome.PlayerId) Place(p.X, p.Z, p.Heading);
        }

        void OnMoved(PlayerMoved moved)
        {
            // Only the server's corrections to our own character arrive here.
            if (moved.PlayerId == client.PlayerId) Place(moved.X, moved.Z, moved.Heading);
        }

        /// <summary>
        /// Puts the character somewhere without telling the server, because
        /// the server already put it there (a correction, or the door spot
        /// when going in or out of a house).
        /// </summary>
        public void Place(float x, float z, float heading)
        {
            transform.SetPositionAndRotation(new Vector3(x, Height, z), Quaternion.Euler(0f, heading, 0f));
            lastSentPos = transform.position;
            lastSentHeading = heading;
            placed = true;
        }

        void LateUpdate()
        {
            if (!placed || client.State != ConnectionState.Connected || (Paused?.Invoke() ?? false)) return;

            // Stay inside the walkable area and out of anything solid, sliding
            // along it, the same way the server does, so it never has to correct us.
            var b = client.Bounds;
            var p = Solids.Resolve(client.Obstacles, client.CharacterRadius, transform.position);
            if (b != null)
            {
                p.x = Mathf.Clamp(p.x, b.X, b.X + b.Width);
                p.z = Mathf.Clamp(p.z, b.Z, b.Z + b.Depth);
            }
            transform.position = p;

            if (Time.unscaledTime < nextSend) return;
            var heading = transform.eulerAngles.y;
            if ((transform.position - lastSentPos).sqrMagnitude < MinDistance * MinDistance &&
                Mathf.Abs(Mathf.DeltaAngle(heading, lastSentHeading)) < MinTurn)
                return;

            nextSend = Time.unscaledTime + SendInterval;
            lastSentPos = transform.position;
            lastSentHeading = heading;
            client.Send(new ClientMessage
            {
                Move = new Move { X = lastSentPos.x, Z = lastSentPos.z, Heading = heading },
            });
        }
    }
}
