using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// Gives a fixed panel (the rail, the top bar, toasts) the same frosted
    /// look as windows: the blurred world from <see cref="BackdropBlur"/>
    /// behind it, lined up with the screen and darkened by the backdrop
    /// tint. The panel needs <c>overflow: hidden</c> so the backdrop is
    /// clipped to its rounded shape. Windows line up their own backdrop
    /// while dragging; see <see cref="Window"/>.
    /// </summary>
    public static class Frosted
    {
        static readonly List<VisualElement> backdrops = new List<VisualElement>();
        static Texture texture;

        /// <summary>Whether any frosted panel exists, so the blur is worth rendering even with no window open.</summary>
        public static bool Any => backdrops.Count > 0;

        /// <summary>Adds a screen-sized backdrop behind <paramref name="panel"/>'s content.</summary>
        public static void Apply(VisualElement panel)
        {
            panel.AddToClassList("pl-frosted");
            var backdrop = new VisualElement { pickingMode = PickingMode.Ignore };
            backdrop.AddToClassList("pl-backdrop");
            panel.Insert(0, backdrop);
            backdrops.Add(backdrop);
            Show(backdrop);

            void Align()
            {
                var screen = panel.panel?.visualTree;
                if (screen == null) return;
                var area = screen.worldBound;
                var at = panel.worldBound;
                if (float.IsNaN(at.x) || float.IsNaN(area.width)) return;
                backdrop.style.left = -(at.x - area.x) - panel.resolvedStyle.borderLeftWidth;
                backdrop.style.top = -(at.y - area.y) - panel.resolvedStyle.borderTopWidth;
                backdrop.style.width = area.width;
                backdrop.style.height = area.height;
            }

            panel.RegisterCallback<GeometryChangedEvent>(_ => Align());
            panel.RegisterCallback<AttachToPanelEvent>(e =>
                e.destinationPanel.visualTree.RegisterCallback<GeometryChangedEvent>(_ => Align()));
            panel.RegisterCallback<DetachFromPanelEvent>(_ => backdrops.Remove(backdrop));
        }

        /// <summary>Sets the blurred world texture, or null for the plain panel colour. Called by <see cref="WindowManager.SetBackdrop"/>.</summary>
        internal static void SetBackdrop(Texture blurred)
        {
            texture = blurred;
            foreach (var b in backdrops) Show(b);
        }

        internal static void Reset()
        {
            backdrops.Clear();
            texture = null;
        }

        static void Show(VisualElement backdrop)
        {
            backdrop.style.display = texture != null ? DisplayStyle.Flex : DisplayStyle.None;
            backdrop.style.backgroundImage = texture is RenderTexture rt
                ? new StyleBackground(Background.FromRenderTexture(rt))
                : new StyleBackground(StyleKeyword.None);
        }
    }
}
