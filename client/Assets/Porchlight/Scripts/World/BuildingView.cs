using Porchlight.Client.Maps;
using Porchlight.Client.UI;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// A town building that anyone can walk into, such as the post office,
    /// built on its <see cref="BuildingMarker"/>. For now it is placeholder
    /// boxes: brick walls with a stone base and white trim, a sign over the
    /// door, windows that glow after dark, and a lantern either side of the
    /// door. The front door swings open while the signed-in player stands
    /// in front of it, since anyone may go in. Holds no game rules.
    /// </summary>
    public sealed class BuildingView : MonoBehaviour
    {
        const float WallHeight = 3.4f;
        const float DoorWidth = 1.1f;
        const float DoorHeight = 2.2f;
        const float DoorOpenDegrees = -95f;
        const float DoorSeconds = 0.45f;
        const float DoorReach = 1.9f;    // metres from the doorstep at which the door opens for you
        const float WindowNightGlow = 1.4f;
        static readonly Vector3 Doorstep = new Vector3(0f, 0f, 0.5f);

        static readonly Color Brick = new Color(0.66f, 0.34f, 0.28f);
        static readonly Color Stone = new Color(0.7f, 0.68f, 0.63f);
        static readonly Color Trim = new Color(0.95f, 0.93f, 0.88f);
        static readonly Color Roof = new Color(0.3f, 0.33f, 0.38f);
        static readonly Color DoorColor = new Color(0.18f, 0.28f, 0.48f);
        static readonly Color SignBoard = new Color(0.96f, 0.92f, 0.8f);
        static readonly Color WindowGlass = new Color(0.22f, 0.25f, 0.3f);
        static readonly Color WindowLight = new Color(1f, 0.6f, 0.28f);

        Transform door;
        float doorT;
        Renderer[] windows;
        float windowGlow = -1f;

        /// <summary>Which building this is (Building.id from the server).</summary>
        public string Id { get; private set; }

        /// <summary>The name the server gave it, such as "Elm Street Post Office".</summary>
        public string Name { get; private set; }

        public BuildingMarker Marker { get; private set; }

        /// <summary>Where players stand to go in and come back out, in world space.</summary>
        public Vector3 Door => transform.TransformPoint(Vector3.forward * BuildingMarker.DoorSpotDistance);

        /// <summary>The middle of the building, a little above the ground: what the camera looks at while you are inside.</summary>
        public Vector3 Middle { get; private set; }

        /// <summary>Builds a building on its marker; its front wall is centred on the marker's origin and faces its +Z.</summary>
        public static BuildingView Create(BuildingMarker marker, Transform parent, string id, string name)
        {
            var view = Create(parent, marker.size, id, name, nameplate: true);
            view.transform.SetPositionAndRotation(marker.transform.position, marker.transform.rotation);
            view.Marker = marker;
            return view;
        }

        /// <summary>
        /// Builds a building of <paramref name="size"/> (metres across and deep)
        /// under <paramref name="parent"/>, its front wall centred on the
        /// parent's origin: on its marker in the world, or in a window's model view.
        /// </summary>
        public static BuildingView Create(Transform parent, Vector2 size, string id, string name, bool nameplate)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<BuildingView>();
            view.Id = id;
            view.Name = name;
            view.Build(size, nameplate);
            return view;
        }

        void Build(Vector2 size, bool nameplate)
        {
            var t = transform;
            var back = new Vector3(0f, 0f, -size.y * 0.5f);
            Middle = new Vector3(0f, 1.2f, -size.y * 0.5f);

            // Body: a stone base, brick walls, a white cornice and a flat slate roof.
            Shapes.Box(t, "Base", back, new Vector3(size.x + 0.2f, 0.35f, size.y + 0.2f), Stone);
            Shapes.Box(t, "Walls", back, new Vector3(size.x, WallHeight, size.y), Brick);
            Shapes.Box(t, "Cornice", back + Vector3.up * WallHeight, new Vector3(size.x + 0.3f, 0.25f, size.y + 0.3f), Trim);
            Shapes.Box(t, "Roof", back + Vector3.up * (WallHeight + 0.25f), new Vector3(size.x - 0.2f, 0.4f, size.y - 0.2f), Roof);
            // A raised front over the door, for the sign.
            Shapes.Box(t, "Pediment", new Vector3(0f, WallHeight, -0.3f), new Vector3(4.2f, 0.9f, 0.6f), Brick);
            Shapes.Box(t, "Pediment cap", new Vector3(0f, WallHeight + 0.9f, -0.3f), new Vector3(4.4f, 0.15f, 0.75f), Trim);

            // Corner pilasters in white, to read as a civic building.
            foreach (var x in new[] { -size.x * 0.5f, size.x * 0.5f })
                Shapes.Box(t, "Pilaster", new Vector3(x, 0f, 0.02f), new Vector3(0.4f, WallHeight, 0.3f), Trim);

            // The door, in a white frame, hinged on its left as you face it, with a step in front.
            Shapes.Box(t, "Step", new Vector3(0f, 0f, 0.35f), new Vector3(2.2f, 0.08f, 0.7f), Stone);
            Shapes.Box(t, "Door frame", Vector3.zero, new Vector3(DoorWidth + 0.3f, DoorHeight + 0.15f, 0.08f), Trim);
            Shapes.Box(t, "Doorway", new Vector3(0f, 0f, 0.045f), new Vector3(DoorWidth, DoorHeight, 0.01f), new Color(0.08f, 0.07f, 0.07f));
            // It swings out toward the street, as a public building's door does.
            var hinge = new GameObject("Door").transform;
            hinge.SetParent(t, false);
            hinge.localPosition = new Vector3(-DoorWidth * 0.5f, 0f, 0.08f);
            door = hinge;
            Shapes.Box(hinge, "Leaf", new Vector3(DoorWidth * 0.5f, 0f, 0f), new Vector3(DoorWidth, DoorHeight, 0.06f), DoorColor);
            var pane = Shapes.Box(hinge, "Pane", new Vector3(DoorWidth * 0.5f, 1.3f, 0f), new Vector3(0.6f, 0.6f, 0.08f), Color.white)
                .GetComponent<Renderer>();

            // Windows along the front, two either side of the door.
            var panes = new System.Collections.Generic.List<Renderer> { pane };
            var spacing = Mathf.Min(1.9f, (size.x * 0.5f - 1.4f) / 2f);
            for (var side = -1; side <= 1; side += 2)
            for (var i = 1; i <= 2; i++)
            {
                var at = new Vector3(side * (0.6f + spacing * i), 0.95f, 0f);
                Shapes.Box(t, "Window frame", at, new Vector3(1.2f, 1.6f, 0.1f), Trim);
                panes.Add(Shapes.Box(t, "Window", at + Vector3.up * 0.1f, new Vector3(1f, 1.4f, 0.12f), Color.white)
                    .GetComponent<Renderer>());
                Shapes.Box(t, "Mullion", at + Vector3.up * 0.1f, new Vector3(0.06f, 1.4f, 0.14f), Trim);
            }
            windows = panes.ToArray();
            foreach (var w in windows)
            {
                w.sharedMaterial = Art.WindowGlass();
                Shapes.SetColor(w, WindowGlass);
            }

            // The sign over the door.
            Shapes.Box(t, "Sign", new Vector3(0f, 2.55f, 0.05f), new Vector3(3.6f, 0.6f, 0.08f), SignBoard);
            var text = new GameObject("Sign text");
            text.transform.SetParent(t, false);
            text.transform.SetLocalPositionAndRotation(new Vector3(0f, 2.85f, 0.095f), Quaternion.LookRotation(Vector3.back));
            var sign = text.AddComponent<TextMesh>();
            sign.font = Art.SignFont;
            sign.fontSize = 64;
            sign.characterSize = 0.045f;
            sign.anchor = TextAnchor.MiddleCenter;
            sign.alignment = TextAlignment.Center;
            sign.fontStyle = FontStyle.Bold;
            sign.text = SignText(Id);
            text.GetComponent<MeshRenderer>().sharedMaterial = Art.Engraving();

            // A lantern either side of the door, on a dusk sensor like the street lamps.
            for (var side = -1; side <= 1; side += 2)
            {
                var lantern = Art.Spawn("PorchLantern", t, new Vector3(side * 1.05f, 2.0f, 0f), Quaternion.identity);
                if (lantern == null) continue;
                var lamp = LampLight.Add(lantern, new Vector3(0f, -0.2f, 0.8f), 6.5f, 1.5f);
                lamp.LightsUpFrom = 0.3f;
            }

            if (nameplate) Nameplates.Add(t, new Vector3(0f, WallHeight + 1.6f, -0.3f), Name, "npc");
        }

        static string SignText(string id) => id switch
        {
            "post-office" => "POST OFFICE",
            _ => id.Replace('-', ' ').ToUpperInvariant(),
        };

        void Update()
        {
            UpdateDoor();
            // Open all hours: the windows are lit whenever it is dark.
            var glow = WindowNightGlow * TimeOfDay.Darkness;
            if (Mathf.Approximately(glow, windowGlow)) return;
            windowGlow = glow;
            foreach (var w in windows) Art.SetGlow(w, glow, WindowLight);
        }

        // The door swings open while you stand in front of it, and closes
        // behind you once you are in. Cosmetic only.
        void UpdateDoor()
        {
            var target = LocalPlayerNear() ? 1f : 0f;
            if (doorT == target) return;
            doorT = Mathf.MoveTowards(doorT, target, Time.deltaTime / DoorSeconds);
            door.localRotation = Quaternion.Euler(0f, DoorOpenDegrees * Mathf.SmoothStep(0f, 1f, doorT), 0f);
        }

        bool LocalPlayerNear()
        {
            var you = CharacterView.LocalPlayer;
            if (you == null || !you.Visible) return false;
            var d = you.transform.position - transform.TransformPoint(Doorstep);
            d.y = 0f;
            return d.sqrMagnitude <= DoorReach * DoorReach;
        }
    }
}
