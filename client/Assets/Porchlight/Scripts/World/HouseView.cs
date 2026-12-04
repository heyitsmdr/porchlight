using Porchlight.Protocol;
using UnityEngine;
using Rect = Porchlight.Protocol.Rect;

namespace Porchlight.Client.World
{
    /// <summary>
    /// A placeholder house: walls, a roof, a door facing the street, and a
    /// porch light that is on while the owner is online.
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

        Renderer walls;
        Renderer lamp;
        Light porchLight;
        Transform flag;
        bool flagModel;
        bool flagUp;

        /// <summary>The front of the house: where the label and door are.</summary>
        public Vector3 Front { get; private set; }

        public static HouseView Create(Transform parent, Rect rect, StreetSide side)
        {
            var go = new GameObject("House");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<HouseView>();

            var center = new Vector3(rect.X + rect.Width * 0.5f, 0f, rect.Z + rect.Depth * 0.5f);
            // The front faces the street: -z for houses north of it, +z for south.
            var toStreet = side == StreetSide.South ? Vector3.forward : Vector3.back;
            view.Front = center + toStreet * (rect.Depth * 0.5f);

            view.walls = Shapes.Box(go.transform, "Walls", center, new Vector3(rect.Width, WallHeight, rect.Depth), VacantWalls)
                .GetComponent<Renderer>();
            Shapes.Box(go.transform, "Roof", center + Vector3.up * WallHeight,
                new Vector3(rect.Width + 0.4f, 0.5f, rect.Depth + 0.4f), Roof);
            Shapes.Box(go.transform, "Door", view.Front + toStreet * 0.03f, new Vector3(0.8f, 1.6f, 0.06f), Door);

            var lampPos = view.Front + toStreet * 0.15f + Vector3.right * 0.8f + Vector3.up * 1.8f;
            var lampGo = Shapes.Box(go.transform, "Porch lamp", lampPos, new Vector3(0.2f, 0.25f, 0.2f), LampOff);
            view.lamp = lampGo.GetComponent<Renderer>();

            // A mailbox on a post beside the front path, with a flag that
            // goes up while there is unread mail.
            var boxPos = view.Front + toStreet * 1.2f + Vector3.left * 0.9f;
            var mailbox = Art.Spawn("Mailbox", go.transform, boxPos, Quaternion.LookRotation(toStreet));
            if (mailbox != null)
            {
                // The model's flag pivots on its own transform; see art/blender/models/mailbox.py.
                view.flag = mailbox.transform.Find("Flag");
                view.flagModel = true;
            }
            else
            {
                Shapes.Box(go.transform, "Mailbox post", boxPos, new Vector3(0.1f, 0.9f, 0.1f), Door);
                Shapes.Box(go.transform, "Mailbox", boxPos + Vector3.up * 0.9f, new Vector3(0.3f, 0.25f, 0.45f), MailboxColor);
                view.flag = Shapes.Box(go.transform, "Mailbox flag", boxPos + new Vector3(0.17f, 0.95f, 0f),
                    new Vector3(0.04f, 0.3f, 0.12f), FlagColor).transform;
            }
            view.ShowFlag(false);

            var lightGo = new GameObject("Porch light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = lampPos + toStreet * 0.4f;
            view.porchLight = lightGo.AddComponent<Light>();
            view.porchLight.type = LightType.Point;
            view.porchLight.color = LampOn;
            view.porchLight.range = 6f;
            view.porchLight.intensity = 3f;
            view.porchLight.enabled = false;
            return view;
        }

        public void SetMailFlag(bool up)
        {
            if (up == flagUp) return;
            flagUp = up;
            ShowFlag(up);
        }

        void ShowFlag(bool up)
        {
            if (flag == null) return;
            // The model's flag swings up from lying along the box; the placeholder just appears.
            if (flagModel) flag.localRotation = up ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.identity;
            else flag.gameObject.SetActive(up);
        }

        public void SetOccupied(bool occupied) => Shapes.SetColor(walls, occupied ? LivedInWalls : VacantWalls);

        /// <summary>The porch light is on while someone is home.</summary>
        public void SetPorchLight(bool on)
        {
            porchLight.enabled = on;
            Shapes.SetColor(lamp, on ? LampOn : LampOff);
        }
    }
}
