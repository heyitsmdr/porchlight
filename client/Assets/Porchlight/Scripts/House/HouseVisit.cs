using System;
using Porchlight.Client.Controls;
using Porchlight.Client.Networking;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.House
{
    /// <summary>
    /// Whether the signed-in player is out on the street or inside a house,
    /// and the walk between the two. Walking into the front door of a house
    /// you may enter (<see cref="HouseView.CanEnter"/>) asks the server to
    /// let you in; once it answers, the character is hidden, stands still
    /// at the door spot, and the camera turns to the house. Inside, holding
    /// a movement key walks the character straight back out the door in
    /// that direction, as does <see cref="Leave"/> (the House window's
    /// Exit house button). The server decides who is inside; this only
    /// predicts walking out, so moving again is instant.
    /// </summary>
    public sealed class HouseVisit : MonoBehaviour
    {
        // The doorway, in the house's own space (its origin is the middle of
        // the front wall, +Z toward the street). The character's centre
        // stops 0.3 m from the wall, so this catches it as it reaches the door.
        const float DoorwayDepth = 0.8f;
        const float DoorwayHalfWidth = 0.55f;
        const float IntoDoor = 0.5f;          // how squarely the character must be walking at the door
        const float HoldToLeave = 0.2f;       // seconds a movement key is held inside before walking out
        const float AnswerTimeout = 3f;       // seconds to wait for the server before moving again

        NeighborhoodClient client;
        NeighborhoodView neighborhood;
        Transform player;
        CharacterView character;
        PlayerMover mover;
        LocalPlayerSync sync;
        OverheadCamera overhead;
        Transform focus;

        float waitingUntil = float.NegativeInfinity;
        bool armed = true;   // false just after walking out, until the keys are let go or the character leaves the doorway
        float held;
        bool released;       // inside: whether every movement key has been let go since going in

        /// <summary>The plot whose house the player is in, or 0 when they are out.</summary>
        public int InsidePlotId { get; private set; }

        public bool IsInside => InsidePlotId != 0;

        /// <summary>The house the player is in, or null when out or while the map loads.</summary>
        public PlotView Plot => IsInside ? neighborhood.Plot(InsidePlotId) : null;

        /// <summary>Raised when the player has gone in, including signing in inside.</summary>
        public event Action Entered;

        /// <summary>Raised when the player walks back out.</summary>
        public event Action Left;

        /// <summary>Raised when the house the player is in may look different, such as once the map has loaded.</summary>
        public event Action Updated;

        bool Waiting => Time.unscaledTime < waitingUntil;

        public void Bind(NeighborhoodClient neighborhoodClient, NeighborhoodView neighborhoodView, Transform playerRoot,
            CharacterView playerCharacter, PlayerMover playerMover, LocalPlayerSync playerSync, OverheadCamera camera)
        {
            client = neighborhoodClient;
            neighborhood = neighborhoodView;
            player = playerRoot;
            character = playerCharacter;
            mover = playerMover;
            sync = playerSync;
            overhead = camera;
            focus = new GameObject("House focus").transform;

            mover.Frozen = () => IsInside || Waiting;
            sync.Paused = () => IsInside || Waiting;

            client.WelcomeReceived += OnWelcome;
            client.PlayerInside += OnInside;
            client.ErrorReceived += OnError;
            neighborhood.Built += ApplyView;
        }

        void OnDestroy()
        {
            if (focus != null) Destroy(focus.gameObject);
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.PlayerInside -= OnInside;
            client.ErrorReceived -= OnError;
            neighborhood.Built -= ApplyView;
        }

        void OnWelcome(Welcome welcome)
        {
            waitingUntil = float.NegativeInfinity;
            var was = InsidePlotId;
            InsidePlotId = 0;
            foreach (var p in welcome.Players)
                if (p.Id == welcome.PlayerId) InsidePlotId = p.InsidePlotId;
            ApplyView(); // the house itself is placed once the map is built
            if (IsInside && was != InsidePlotId) Entered?.Invoke();
            else if (!IsInside && was != 0) Left?.Invoke();
        }

        void OnInside(PlayerInside inside)
        {
            if (inside.PlayerId != client.PlayerId) return;
            waitingUntil = float.NegativeInfinity;
            // Coming out was already shown when the player asked for it.
            if (inside.PlotId == 0 || inside.PlotId == InsidePlotId) return;
            InsidePlotId = inside.PlotId;
            released = false; // the key that walked us in doesn't walk us back out
            held = 0f;
            var door = Plot != null ? Plot.Door : player.position;
            sync.Place(door.x, door.z, player.eulerAngles.y); // the server stands us at the door spot
            ApplyView();
            Entered?.Invoke();
        }

        void OnError(string message)
        {
            // Refused at the door: walk on.
            waitingUntil = float.NegativeInfinity;
        }

        /// <summary>Walks back out of the house, onto the front path, facing the street.</summary>
        public void Leave()
        {
            var house = Plot?.House;
            Leave(house != null ? Quaternion.LookRotation(house.transform.forward).eulerAngles.y : player.eulerAngles.y);
        }

        /// <summary>Walks back out of the house, appearing at the door facing <paramref name="heading"/>.</summary>
        public void Leave(float heading)
        {
            if (!IsInside) return;
            var door = Plot != null ? Plot.Door : player.position;
            client.Send(new ClientMessage { LeaveHouse = new LeaveHouse { Heading = heading } });
            InsidePlotId = 0;
            armed = false;
            held = 0f;
            sync.Place(door.x, door.z, heading);
            ApplyView();
            Left?.Invoke();
        }

        // Shows or hides the character and points the camera at it or at the house.
        void ApplyView()
        {
            character.SetVisible(!IsInside);
            var house = Plot?.House;
            if (IsInside && house != null)
            {
                focus.position = house.transform.TransformPoint(house.Middle);
                overhead.Target = focus;
            }
            else overhead.Target = player;
            Updated?.Invoke();
        }

        void Update()
        {
            if (client.State != ConnectionState.Connected) return;
            if (IsInside) UpdateInside();
            else if (!Waiting) UpdateOutside();
        }

        // Holding a movement key walks the character back out, in that direction.
        // The key that walked the character in has to be let go first, so
        // holding it doesn't go in and straight back out.
        void UpdateInside()
        {
            var intent = mover.Intent;
            if (!released)
            {
                released = intent == Vector3.zero;
                return;
            }
            held = intent == Vector3.zero ? 0f : held + Time.unscaledDeltaTime;
            if (held >= HoldToLeave) Leave(Quaternion.LookRotation(intent).eulerAngles.y);
        }

        // Walking into the doorway of a house you may enter takes you in.
        void UpdateOutside()
        {
            var intent = mover.Intent;
            var inDoorway = false;
            foreach (var plot in neighborhood.Plots)
            {
                var house = plot.House;
                if (house == null || !house.CanEnter) continue;
                var local = house.transform.InverseTransformPoint(player.position);
                if (local.z > DoorwayDepth || local.z < -0.2f || Mathf.Abs(local.x) > DoorwayHalfWidth) continue;
                inDoorway = true;
                if (!armed || Vector3.Dot(intent, -house.transform.forward) < IntoDoor) continue;
                waitingUntil = Time.unscaledTime + AnswerTimeout;
                client.Send(new ClientMessage { EnterHouse = new EnterHouse { PlotId = plot.Id } });
                return;
            }
            // Just out of the door: going straight back in needs the keys let go first.
            if (!armed && (intent == Vector3.zero || !inDoorway)) armed = true;
        }
    }
}
