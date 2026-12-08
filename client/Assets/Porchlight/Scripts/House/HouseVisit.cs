using System;
using Porchlight.Client.Controls;
using Porchlight.Client.Networking;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.House
{
    /// <summary>
    /// Whether the signed-in player is out on the street, inside a house,
    /// or inside a town building such as the post office, and the walk
    /// between them. Walking into the front door of a house you may enter
    /// (<see cref="HouseView.CanEnter"/>), or of any town building, asks the
    /// server to let you in; once it answers, the character is hidden,
    /// stands still at the door spot, and the camera turns to the building.
    /// Inside, holding a movement key walks the character straight back out
    /// the door in that direction, as does <see cref="Leave"/> (the House
    /// and Post Office windows' exit buttons). The server decides who is
    /// inside; this only predicts walking out, so moving again is instant.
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

        /// <summary>The plot whose house the player is in, or 0 when they are not in a house.</summary>
        public int InsidePlotId { get; private set; }

        /// <summary>The town building the player is in (such as "post-office"), or null.</summary>
        public string InsideBuildingId { get; private set; }

        public bool IsInsideHouse => InsidePlotId != 0;
        public bool IsInsideBuilding => !string.IsNullOrEmpty(InsideBuildingId);
        public bool IsInside => IsInsideHouse || IsInsideBuilding;

        /// <summary>The house the player is in, or null when not in one or while the map loads.</summary>
        public PlotView Plot => IsInsideHouse ? neighborhood.Plot(InsidePlotId) : null;

        /// <summary>The town building the player is in, or null when not in one or while the map loads.</summary>
        public BuildingView Building => IsInsideBuilding ? neighborhood.Building(InsideBuildingId) : null;

        /// <summary>Raised when the player has gone in (a house or a building), including signing in inside.</summary>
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
            var wasPlot = InsidePlotId;
            var wasBuilding = InsideBuildingId;
            var wasInside = IsInside;
            InsidePlotId = 0;
            InsideBuildingId = null;
            foreach (var p in welcome.Players)
                if (p.Id == welcome.PlayerId)
                {
                    InsidePlotId = p.InsidePlotId;
                    InsideBuildingId = string.IsNullOrEmpty(p.InsideBuildingId) ? null : p.InsideBuildingId;
                }
            ApplyView(); // the house itself is placed once the map is built
            if (IsInside && (wasPlot != InsidePlotId || wasBuilding != InsideBuildingId)) Entered?.Invoke();
            else if (!IsInside && wasInside) Left?.Invoke();
        }

        void OnInside(PlayerInside inside)
        {
            if (inside.PlayerId != client.PlayerId) return;
            waitingUntil = float.NegativeInfinity;
            var building = string.IsNullOrEmpty(inside.BuildingId) ? null : inside.BuildingId;
            // Coming out was already shown when the player asked for it.
            if (inside.PlotId == 0 && building == null) return;
            if (inside.PlotId == InsidePlotId && building == InsideBuildingId) return;
            InsidePlotId = inside.PlotId;
            InsideBuildingId = building;
            released = false; // the key that walked us in doesn't walk us back out
            held = 0f;
            var door = DoorSpot();
            sync.Place(door.x, door.z, player.eulerAngles.y); // the server stands us at the door spot
            ApplyView();
            Entered?.Invoke();
        }

        void OnError(string message)
        {
            // Refused at the door: walk on.
            waitingUntil = float.NegativeInfinity;
        }

        /// <summary>Walks back out of the house or building, onto the front path, facing the street.</summary>
        public void Leave()
        {
            var front = Front();
            Leave(front != null ? Quaternion.LookRotation(front.forward).eulerAngles.y : player.eulerAngles.y);
        }

        /// <summary>Walks back out of the house or building, appearing at the door facing <paramref name="heading"/>.</summary>
        public void Leave(float heading)
        {
            if (!IsInside) return;
            var door = DoorSpot();
            client.Send(new ClientMessage { LeaveHouse = new LeaveHouse { Heading = heading } });
            InsidePlotId = 0;
            InsideBuildingId = null;
            armed = false;
            held = 0f;
            sync.Place(door.x, door.z, heading);
            ApplyView();
            Left?.Invoke();
        }

        // Where the player stands while inside, and comes back out.
        Vector3 DoorSpot() =>
            Building != null ? Building.Door : Plot != null ? Plot.Door : player.position;

        // The front of the house or building the player is in: it faces the street.
        Transform Front() => Building != null ? Building.transform : Plot?.House != null ? Plot.House.transform : null;

        // Shows or hides the character and points the camera at it or at the house or building.
        void ApplyView()
        {
            character.SetVisible(!IsInside);
            var house = Plot?.House;
            var building = Building;
            if (IsInside && building != null)
            {
                focus.position = building.transform.TransformPoint(building.Middle);
                overhead.Target = focus;
            }
            else if (IsInside && house != null)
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

        // Walking into the doorway of a house you may enter, or of a town building, takes you in.
        void UpdateOutside()
        {
            var intent = mover.Intent;
            var inDoorway = false;
            foreach (var plot in neighborhood.Plots)
            {
                var house = plot.House;
                if (house == null || !house.CanEnter || !InDoorway(house.transform)) continue;
                inDoorway = true;
                if (!armed || Vector3.Dot(intent, -house.transform.forward) < IntoDoor) continue;
                waitingUntil = Time.unscaledTime + AnswerTimeout;
                client.Send(new ClientMessage { EnterHouse = new EnterHouse { PlotId = plot.Id } });
                return;
            }
            foreach (var building in neighborhood.Buildings)
            {
                if (building == null || !InDoorway(building.transform)) continue;
                inDoorway = true;
                if (!armed || Vector3.Dot(intent, -building.transform.forward) < IntoDoor) continue;
                waitingUntil = Time.unscaledTime + AnswerTimeout;
                client.Send(new ClientMessage { EnterBuilding = new EnterBuilding { BuildingId = building.Id } });
                return;
            }
            // Just out of the door: going straight back in needs the keys let go first.
            if (!armed && (intent == Vector3.zero || !inDoorway)) armed = true;
        }

        // Whether the character is in the doorway of a front wall whose middle is at front's origin.
        bool InDoorway(Transform front)
        {
            var local = front.InverseTransformPoint(player.position);
            return local.z <= DoorwayDepth && local.z >= -0.2f && Mathf.Abs(local.x) <= DoorwayHalfWidth;
        }
    }
}
