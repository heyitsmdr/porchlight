using Porchlight.Client.Maps;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// A house: walls, a roof, a door facing the street, windows that glow
    /// after dark while someone lives here, a porch lantern that is lit
    /// while the owner is online, a brass plaque on the front door with the
    /// owner's name, and a mailbox. A small house is the
    /// <c>HouseSmall</c> model (art/blender/models/house_small.py), whose
    /// front door swings open while you stand near it, if you may go in
    /// (<see cref="CanEnter"/>); bigger
    /// sizes are placeholder boxes until they have models.
    /// </summary>
    public sealed class HouseView : MonoBehaviour
    {
        const float WallHeight = 2.4f;
        static readonly Color VacantWalls = new Color(0.62f, 0.6f, 0.56f);
        static readonly Color LivedInWalls = new Color(0.93f, 0.86f, 0.72f);
        static readonly Color Roof = new Color(0.55f, 0.27f, 0.22f);
        static readonly Color Door = new Color(0.35f, 0.22f, 0.14f);
        static readonly Color LampOff = new Color(0.25f, 0.25f, 0.25f);
        static readonly Color LampOn = new Color(1f, 0.85f, 0.45f);
        static readonly Color MailboxColor = new Color(0.3f, 0.38f, 0.55f);
        static readonly Color FlagColor = new Color(0.85f, 0.2f, 0.15f);
        static readonly Color WindowFrame = new Color(0.96f, 0.9f, 0.78f);
        static readonly Color WindowGlass = new Color(0.22f, 0.25f, 0.3f);
        static readonly Color WindowLight = new Color(1f, 0.6f, 0.28f);
        const float WindowNightGlow = 1.4f;

        static readonly Color Brass = new Color(0.86f, 0.67f, 0.32f);

        // The middle of the name plaque's back, centred on the dark rail across the model's door
        // (art/blender/models/house_small.py: the rail is 0.16 m tall, its base 1.1 m up the door,
        // which starts 0.23 m up, so its middle is 1.41 m up; its face is 0.025 m behind the wall).
        static readonly Vector3 ModelPlaque = new Vector3(0f, 1.41f, -0.025f);
        static readonly Vector3 PlaceholderPlaque = new Vector3(0f, 1.2f, 0.06f);
        static readonly Vector2 PlaqueSize = new Vector2(0.56f, 0.13f);
        const float PlaqueThickness = 0.012f;

        static readonly Color VacantTint = new Color(0.78f, 0.78f, 0.8f); // the model, dimmed while nobody lives here

        // The front door of the model. Angles match art/blender/models/house_small.py
        // (+90 about Z there arrives as -90 about Y here, because the export mirrors X).
        const float FrontDoorOpenDegrees = -90f;
        const float FrontDoorSeconds = 0.45f;
        const float FrontDoorReach = 1.9f;   // metres from the doorstep at which the door opens for you
        static readonly Vector3 Doorstep = new Vector3(0f, 0f, 0.5f);

        Renderer walls;              // placeholder walls; null on the model
        Renderer[] windows;          // placeholder window panes, or the model's body and door, whose glass glows
        Renderer[] tinted;           // the model's renderers, dimmed while vacant
        Transform frontDoor;
        GameObject plaque;
        TextMesh plaqueText;
        float frontDoorT;
        bool occupied;
        float windowGlow = -1f;
        LampLight lantern;           // the lantern model, when it is built
        Renderer lamp;               // placeholder lamp otherwise, with porchLight
        Light porchLight;
        // Angles match art/blender/models/mailbox.py.
        const float FlagUpDegrees = -90f;
        const float DoorOpenDegrees = 95f;
        const float FlagSeconds = 0.35f;
        const float DoorSeconds = 0.3f;

        Transform flag;
        Transform mailDoor;
        bool mailboxModel;
        bool flagUp, doorOpen;
        float flagT, doorT;   // 0 = down/closed, 1 = up/open

        /// <summary>
        /// Whether the signed-in player may go in: their own house for now,
        /// later also houses they have been let into. The front door only
        /// opens for them, and only here.
        /// </summary>
        public bool CanEnter { get; set; }

        /// <summary>The front of the house, from its plot marker: where the label and door are.</summary>
        public Vector3 Front { get; private set; }

        /// <summary>Where the plot's label floats: above the front of the roof.</summary>
        public Vector3 LabelAnchor { get; private set; }

        /// <summary>The top of the chimney's flue, where smoke comes out.</summary>
        public Transform Chimney { get; private set; }

        /// <summary>The middle of the house, a little above the ground: what the camera looks at while you are inside.</summary>
        public Vector3 Middle { get; private set; }

        ChimneySmoke smoke;

        /// <summary>Smoke rises from the chimney while someone is inside and online.</summary>
        public void SetChimneySmoke(bool on)
        {
            if (smoke == null && on && Chimney != null) smoke = ChimneySmoke.Add(Chimney);
            if (smoke != null) smoke.On = on;
        }

        /// <summary>The mailbox beside the front path: the model, or placeholder shapes.</summary>
        public GameObject Mailbox { get; private set; }

        /// <summary>
        /// Builds a house under <paramref name="parent"/>, which sits on a
        /// plot marker: the front wall is centred on the parent's origin and
        /// faces its +Z, toward the street. <paramref name="size"/> is the
        /// footprint's width and depth.
        /// </summary>
        public static HouseView Create(Transform parent, Vector2 size)
        {
            var go = new GameObject("House");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<HouseView>();

            var toStreet = Vector3.forward;
            view.Front = Vector3.zero;
            view.Middle = new Vector3(0f, 1.2f, -size.y * 0.5f);

            Vector3 lampPos;
            var model = size == HouseSizes.Footprint(HouseSize.S)
                ? Art.Spawn("HouseSmall", go.transform, Vector3.zero, Quaternion.identity)
                : null;
            if (model != null)
            {
                // See art/blender/models/house_small.py for the model's parts.
                view.frontDoor = model.transform.Find("Door");
                view.Chimney = model.transform.Find("Smoke");
                var mount = model.transform.Find("LanternMount");
                lampPos = mount != null ? mount.localPosition : new Vector3(-0.74f, 1.8f, 0f);
                view.tinted = model.GetComponentsInChildren<Renderer>();
                view.windows = view.tinted;
                view.LabelAnchor = view.Front + Vector3.up * 5f;
                view.BuildPlaque(ModelPlaque, view.frontDoor);
            }
            else
            {
                lampPos = view.BuildPlaceholder(size);
                view.LabelAnchor = view.Front + Vector3.up * 3.3f;
                view.BuildPlaque(PlaceholderPlaque, null);
            }

            // The porch lantern on the wall beside the door, lit while the owner is online.
            var lantern = Art.Spawn("PorchLantern", go.transform, lampPos, Quaternion.LookRotation(toStreet));
            if (lantern != null)
            {
                // The light sits out in front of the lantern so it pools on the path, not as a hot spot on the wall.
                view.lantern = LampLight.Add(lantern, new Vector3(0f, -0.2f, 0.8f), 6.5f, 1.5f);
                view.lantern.On = false;
            }
            else
            {
                view.lamp = Shapes.Box(go.transform, "Porch lamp", lampPos + toStreet * 0.15f, new Vector3(0.2f, 0.25f, 0.2f), LampOff)
                    .GetComponent<Renderer>();
            }

            // A mailbox on a post beside the front path. Its flag goes up
            // while there is unread mail, and its door opens while the owner
            // is using it.
            var boxPos = PlotMarker.MailboxLocal; // the map exports this spot for the server
            var mailbox = Art.Spawn("Mailbox", go.transform, boxPos, Quaternion.LookRotation(toStreet));
            if (mailbox != null)
            {
                // The model's flag and door pivot on their own transforms; see art/blender/models/mailbox.py.
                view.flag = mailbox.transform.Find("Flag");
                view.mailDoor = mailbox.transform.Find("Door");
                view.mailboxModel = true;
            }
            else
            {
                mailbox = new GameObject("Mailbox");
                mailbox.transform.SetParent(go.transform, false);
                mailbox.transform.SetLocalPositionAndRotation(boxPos, Quaternion.LookRotation(toStreet));
                Shapes.Box(mailbox.transform, "Post", Vector3.zero, new Vector3(0.1f, 0.9f, 0.1f), Door);
                Shapes.Box(mailbox.transform, "Box", Vector3.up * 0.9f, new Vector3(0.3f, 0.25f, 0.45f), MailboxColor);
                view.flag = Shapes.Box(mailbox.transform, "Flag", new Vector3(-0.17f, 0.95f, 0f),
                    new Vector3(0.04f, 0.3f, 0.12f), FlagColor).transform;
            }
            view.Mailbox = mailbox;
            view.PoseMailbox();

            if (view.lantern == null)
            {
                var lightGo = new GameObject("Porch light");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = lampPos + toStreet * 0.55f;
                view.porchLight = lightGo.AddComponent<Light>();
                view.porchLight.type = LightType.Point;
                view.porchLight.color = LampOn;
                view.porchLight.range = 6f;
                view.porchLight.intensity = 3f;
                view.porchLight.enabled = false;
            }
            return view;
        }

        /// <summary>
        /// Builds a placeholder house of boxes for sizes without a model yet.
        /// Returns where the porch lantern goes.
        /// </summary>
        Vector3 BuildPlaceholder(Vector2 size)
        {
            var toStreet = Vector3.forward;
            var center = new Vector3(0f, 0f, -size.y * 0.5f);
            // The placeholder has no chimney; smoke comes out of the back of the roof.
            Chimney = new GameObject("Smoke").transform;
            Chimney.SetParent(transform, false);
            Chimney.localPosition = new Vector3(size.x * 0.3f, WallHeight + 0.6f, -size.y * 0.75f);
            walls = Shapes.Box(transform, "Walls", center, new Vector3(size.x, WallHeight, size.y), VacantWalls)
                .GetComponent<Renderer>();
            Shapes.Box(transform, "Roof", center + Vector3.up * WallHeight,
                new Vector3(size.x + 0.4f, 0.5f, size.y + 0.4f), Roof);
            Shapes.Box(transform, "Door", Front + toStreet * 0.03f, new Vector3(0.8f, 1.6f, 0.06f), Door);

            // Front windows either side of the door. They glow warm after dark while someone lives here.
            var windowOffset = Mathf.Min(1.65f, size.x * 0.5f - 0.6f);
            if (windowOffset > 1.35f)
            {
                windows = new Renderer[2];
                for (var i = 0; i < 2; i++)
                {
                    var at = Front + Vector3.right * (i == 0 ? -windowOffset : windowOffset) + Vector3.up * 0.95f;
                    Shapes.Box(transform, "Window frame", at, new Vector3(1.0f, 1.0f, 0.1f), WindowFrame);
                    var glass = Shapes.Box(transform, "Window", at + Vector3.up * 0.1f, new Vector3(0.8f, 0.8f, 0.12f), Color.white)
                        .GetComponent<Renderer>();
                    glass.sharedMaterial = Art.WindowGlass();
                    Shapes.SetColor(glass, WindowGlass);
                    Shapes.Box(transform, "Mullion", at + Vector3.up * 0.1f, new Vector3(0.06f, 0.8f, 0.14f), WindowFrame);
                    Shapes.Box(transform, "Transom", at + Vector3.up * 0.47f, new Vector3(0.8f, 0.06f, 0.14f), WindowFrame);
                    windows[i] = glass;
                }
            }
            return Front + Vector3.right * 0.62f + Vector3.up * 1.75f;
        }

        // A brass plaque whose back is centred on backMiddle (the house's own space,
        // door shut), with room for a name engraved on it. On the model it
        // rides on the door, so it swings open with it.
        void BuildPlaque(Vector3 backMiddle, Transform door)
        {
            var toStreet = Vector3.forward;
            plaque = new GameObject("Name plaque");
            plaque.transform.SetParent(transform, false);
            plaque.transform.localPosition = backMiddle;
            Shapes.Box(plaque.transform, "Plate", new Vector3(0f, -PlaqueSize.y * 0.5f, PlaqueThickness * 0.5f),
                new Vector3(PlaqueSize.x, PlaqueSize.y, PlaqueThickness), Brass);

            var text = new GameObject("Name");
            text.transform.SetParent(plaque.transform, false);
            text.transform.SetLocalPositionAndRotation(toStreet * (PlaqueThickness + 0.002f),
                Quaternion.LookRotation(-toStreet)); // a TextMesh reads from its -Z side
            plaqueText = text.AddComponent<TextMesh>();
            plaqueText.font = Art.SignFont;
            plaqueText.fontSize = 64;
            plaqueText.characterSize = 0.01f;
            plaqueText.anchor = TextAnchor.MiddleCenter;
            plaqueText.alignment = TextAlignment.Center;
            text.GetComponent<MeshRenderer>().sharedMaterial = Art.Engraving();

            if (door != null) plaque.transform.SetParent(door, true);
            plaque.SetActive(false);
        }

        /// <summary>The owner's name on the front door, or no plaque while the house is vacant.</summary>
        public void SetDoorName(string ownerName)
        {
            if (plaque == null) return;
            var has = !string.IsNullOrWhiteSpace(ownerName);
            plaque.SetActive(has);
            if (!has || plaqueText.text == ownerName) return;

            // Shrink the name to fit inside the plaque's margins.
            plaqueText.text = ownerName;
            var size = plaqueText.GetComponent<MeshRenderer>().localBounds.size;
            var fit = Mathf.Min(PlaqueSize.x * 0.86f / Mathf.Max(size.x, 1e-4f), PlaqueSize.y * 0.72f / Mathf.Max(size.y, 1e-4f));
            plaqueText.transform.localScale = Vector3.one * fit;
        }

        /// <summary>Raises or lowers the mailbox flag.</summary>
        public void SetMailFlag(bool up) => flagUp = up;

        /// <summary>Opens or closes the mailbox door. The placeholder mailbox has no door.</summary>
        public void SetMailboxOpen(bool open) => doorOpen = open;

        void Update()
        {
            UpdateWindows();
            UpdateFrontDoor();
            var flagTarget = flagUp ? 1f : 0f;
            var doorTarget = doorOpen ? 1f : 0f;
            if (flagT == flagTarget && doorT == doorTarget) return;
            flagT = Mathf.MoveTowards(flagT, flagTarget, Time.deltaTime / FlagSeconds);
            doorT = Mathf.MoveTowards(doorT, doorTarget, Time.deltaTime / DoorSeconds);
            PoseMailbox();
        }

        void PoseMailbox()
        {
            if (!mailboxModel)
            {
                // The placeholder flag just appears.
                if (flag != null) flag.gameObject.SetActive(flagT > 0.5f);
                return;
            }
            if (flag != null) flag.localRotation = Quaternion.Euler(FlagUpDegrees * Mathf.SmoothStep(0f, 1f, flagT), 0f, 0f);
            if (mailDoor != null) mailDoor.localRotation = Quaternion.Euler(DoorOpenDegrees * Mathf.SmoothStep(0f, 1f, doorT), 0f, 0f);
        }

        // The model's front door swings open while you stand near the doorstep of a house you may
        // go in, and closes when you leave. Neighbours walking up don't open it, so each player
        // sees only their own way in open. Cosmetic only, so the server knows nothing of it.
        void UpdateFrontDoor()
        {
            if (frontDoor == null) return;
            var target = CanEnter && LocalPlayerNear() ? 1f : 0f;
            if (frontDoorT == target) return;
            frontDoorT = Mathf.MoveTowards(frontDoorT, target, Time.deltaTime / FrontDoorSeconds);
            frontDoor.localRotation = Quaternion.Euler(0f, FrontDoorOpenDegrees * Mathf.SmoothStep(0f, 1f, frontDoorT), 0f);
        }

        bool LocalPlayerNear()
        {
            var you = CharacterView.LocalPlayer;
            if (you == null || !you.Visible) return false; // inside: the door shuts behind you
            var d = you.transform.position - transform.TransformPoint(Doorstep);
            d.y = 0f;
            return d.sqrMagnitude <= FrontDoorReach * FrontDoorReach;
        }

        void UpdateWindows()
        {
            if (windows == null) return;
            var glow = occupied ? WindowNightGlow * TimeOfDay.Darkness : 0f;
            if (Mathf.Approximately(glow, windowGlow)) return;
            windowGlow = glow;
            // The model's glass has its own warm glow colour in the palette, so it takes no tint.
            var tint = tinted != null ? Color.white : WindowLight;
            foreach (var w in windows) Art.SetGlow(w, glow, tint);
        }

        public void SetOccupied(bool occupied)
        {
            this.occupied = occupied;
            if (walls != null) Shapes.SetColor(walls, occupied ? LivedInWalls : VacantWalls);
            if (tinted != null)
                foreach (var r in tinted) Shapes.SetColor(r, occupied ? Color.white : VacantTint);
        }

        /// <summary>The porch light is on while someone is home.</summary>
        public void SetPorchLight(bool on)
        {
            if (lantern != null)
            {
                lantern.On = on;
                return;
            }
            porchLight.enabled = on;
            Shapes.SetColor(lamp, on ? LampOn : LampOff);
        }
    }
}
