using Porchlight.Client.Maps;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// A placeholder house: walls, a roof, a door facing the street, front
    /// windows that glow after dark while someone lives here, a porch
    /// lantern that is lit while the owner is online, and a mailbox.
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

        Renderer walls;
        Renderer[] windows;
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

        /// <summary>The front of the house, from its plot marker: where the label and door are.</summary>
        public Vector3 Front { get; private set; }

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
            var center = new Vector3(0f, 0f, -size.y * 0.5f);
            view.Front = Vector3.zero;

            view.walls = Shapes.Box(go.transform, "Walls", center, new Vector3(size.x, WallHeight, size.y), VacantWalls)
                .GetComponent<Renderer>();
            Shapes.Box(go.transform, "Roof", center + Vector3.up * WallHeight,
                new Vector3(size.x + 0.4f, 0.5f, size.y + 0.4f), Roof);
            Shapes.Box(go.transform, "Door", view.Front + toStreet * 0.03f, new Vector3(0.8f, 1.6f, 0.06f), Door);

            // Front windows either side of the door. They glow warm after dark while someone lives here.
            var windowOffset = Mathf.Min(1.65f, size.x * 0.5f - 0.6f);
            if (windowOffset > 1.35f)
            {
                view.windows = new Renderer[2];
                for (var i = 0; i < 2; i++)
                {
                    var at = view.Front + Vector3.right * (i == 0 ? -windowOffset : windowOffset) + Vector3.up * 0.95f;
                    Shapes.Box(go.transform, "Window frame", at, new Vector3(1.0f, 1.0f, 0.1f), WindowFrame);
                    var glass = Shapes.Box(go.transform, "Window", at + Vector3.up * 0.1f, new Vector3(0.8f, 0.8f, 0.12f), Color.white)
                        .GetComponent<Renderer>();
                    glass.sharedMaterial = Art.WindowGlass();
                    Shapes.SetColor(glass, WindowGlass);
                    Shapes.Box(go.transform, "Mullion", at + Vector3.up * 0.1f, new Vector3(0.06f, 0.8f, 0.14f), WindowFrame);
                    Shapes.Box(go.transform, "Transom", at + Vector3.up * 0.47f, new Vector3(0.8f, 0.06f, 0.14f), WindowFrame);
                    view.windows[i] = glass;
                }
            }

            // The porch lantern on the wall beside the door, lit while the owner is online.
            var lampPos = view.Front + Vector3.right * 0.62f + Vector3.up * 1.75f;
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

        /// <summary>Raises or lowers the mailbox flag.</summary>
        public void SetMailFlag(bool up) => flagUp = up;

        /// <summary>Opens or closes the mailbox door. The placeholder mailbox has no door.</summary>
        public void SetMailboxOpen(bool open) => doorOpen = open;

        void Update()
        {
            UpdateWindows();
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

        void UpdateWindows()
        {
            if (windows == null) return;
            var glow = occupied ? WindowNightGlow * TimeOfDay.Darkness : 0f;
            if (Mathf.Approximately(glow, windowGlow)) return;
            windowGlow = glow;
            foreach (var w in windows) Art.SetGlow(w, glow, WindowLight);
        }

        public void SetOccupied(bool occupied)
        {
            this.occupied = occupied;
            Shapes.SetColor(walls, occupied ? LivedInWalls : VacantWalls);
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
