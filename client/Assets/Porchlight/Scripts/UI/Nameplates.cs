using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// A name floating over something in the world: a neighbour's head or a
    /// shop. It is UI, not a 3D object, so it stays the same size and crisp
    /// at any zoom. It goes away by itself when its target is destroyed.
    /// </summary>
    public sealed class Nameplate : Label
    {
        /// <summary>What it floats over. When this is destroyed, the plate is removed.</summary>
        public Transform Target { get; }

        /// <summary>Where it floats, in the target's own space: above a head, over a sign.</summary>
        public Vector3 Offset { get; set; }

        /// <summary>Hide it without removing it, such as while a neighbour is inside.</summary>
        public bool Shown { get; set; } = true;

        internal Nameplate(Transform target, Vector3 offset, string text) : base(text)
        {
            Target = target;
            Offset = offset;
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            AddToClassList("pl-nameplate");
        }

        public void Remove() => Nameplates.Remove(this);
    }

    /// <summary>
    /// Keeps every <see cref="Nameplate"/> over its target. Plates sit in
    /// their own UI layer behind the HUD and windows, and fade out with
    /// distance so a crowded street doesn't fill the screen with names.
    /// Positions are worked out in LateUpdate, after the camera has moved.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class Nameplates : MonoBehaviour
    {
        const float FadeStart = 28f;  // metres from the camera
        const float FadeEnd = 40f;

        static readonly List<Nameplate> plates = new List<Nameplate>();
        static VisualElement layer;

        internal static void Attach(GameObject host, VisualElement nameplateLayer)
        {
            plates.Clear(); // statics survive entering Play Mode without a domain reload
            layer = nameplateLayer;
            host.AddComponent<Nameplates>();
        }

        /// <summary>
        /// Adds a plate over <paramref name="target"/>. <paramref name="variant"/>,
        /// if given, adds the class <c>pl-nameplate--{variant}</c>, such as <c>npc</c>.
        /// </summary>
        public static Nameplate Add(Transform target, Vector3 offset, string text, string variant = null)
        {
            var plate = new Nameplate(target, offset, text);
            if (!string.IsNullOrEmpty(variant)) plate.AddToClassList($"pl-nameplate--{variant}");
            plate.style.visibility = Visibility.Hidden; // until it has been placed
            layer?.Add(plate);
            plates.Add(plate);
            return plate;
        }

        internal static void Remove(Nameplate plate)
        {
            plates.Remove(plate);
            plate.RemoveFromHierarchy();
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            var panel = layer?.panel;
            for (var i = plates.Count - 1; i >= 0; i--)
            {
                var plate = plates[i];
                if (plate.Target == null)
                {
                    plates.RemoveAt(i);
                    plate.RemoveFromHierarchy();
                    continue;
                }
                if (cam == null || panel == null || !plate.Shown || !plate.Target.gameObject.activeInHierarchy)
                {
                    plate.style.visibility = Visibility.Hidden;
                    continue;
                }

                var world = plate.Target.TransformPoint(plate.Offset);
                var screen = cam.WorldToScreenPoint(world);
                if (screen.z <= 0.1f)
                {
                    plate.style.visibility = Visibility.Hidden; // behind the camera
                    continue;
                }
                var opacity = 1f - Mathf.InverseLerp(FadeStart, FadeEnd, screen.z);
                if (opacity <= 0f)
                {
                    plate.style.visibility = Visibility.Hidden;
                    continue;
                }

                // The plate's bottom middle sits on the point; USS translates it up and left by half.
                var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
                plate.style.left = p.x;
                plate.style.top = p.y;
                plate.style.opacity = opacity;
                plate.style.visibility = Visibility.Visible;
            }
        }
    }
}
