using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>One button on the <see cref="Rail"/>.</summary>
    public sealed class RailEntry
    {
        public string Label;
        public string Icon;               // a name from Icon.Paths
        public Key Hotkey = Key.None;     // shown in the hover label; the window or feature handles the key itself
        public Func<bool> IsOpen;         // marks the button while its window is open
        public Action Toggle;
        public Func<int> Badge;           // a count to show on the button, such as unread letters; 0 for none
    }

    /// <summary>
    /// The launcher attached to the left edge of the screen: a button per window,
    /// with a hover label and hotkey, a mark while the window is open and a
    /// badge for things waiting. Its width is kept clear of windows.
    /// </summary>
    public sealed class Rail : VisualElement
    {
        public const float Width = 52f;

        /// <summary>Space windows keep clear on the left: the rail, which is attached to the screen's edge, and a gap.</summary>
        public const float Inset = Width + 8f;

        readonly VisualElement buttons;
        readonly Label tipLabel, tipKey;

        /// <summary>
        /// The hover label. The rail clips its content to its rounded shape,
        /// so the label lives outside it: add this to the same layer as the rail.
        /// </summary>
        public VisualElement Tip { get; }
        readonly List<(RailEntry entry, VisualElement button, VisualElement mark, Label badge, Icon icon)> items =
            new List<(RailEntry, VisualElement, VisualElement, Label, Icon)>();

        public Rail()
        {
            AddToClassList("pl-rail");
            var logo = new Icon("porchlight", 22f);
            logo.AddToClassList("pl-rail__logo");
            Add(logo);
            buttons = new VisualElement();
            buttons.AddToClassList("pl-rail__buttons");
            Add(buttons);

            Tip = new VisualElement { pickingMode = PickingMode.Ignore };
            Tip.AddToClassList("pl-rail__tip");
            tipLabel = new Label();
            tipLabel.AddToClassList("pl-rail__tip-label");
            tipKey = new Label();
            tipKey.AddToClassList("pl-rail__tip-key");
            Tip.Add(tipLabel);
            Tip.Add(tipKey);
        }

        void ShowTip(RailEntry entry, VisualElement button)
        {
            tipLabel.text = entry.Label;
            tipKey.text = entry.Hotkey != Key.None ? KeyName(entry.Hotkey) : "";
            tipKey.style.display = entry.Hotkey != Key.None ? DisplayStyle.Flex : DisplayStyle.None;
            var origin = Tip.parent?.worldBound.position ?? Vector2.zero;
            Tip.style.left = worldBound.xMax - origin.x + 6f;
            Tip.style.top = button.worldBound.center.y - origin.y - 13f;
            Tip.style.display = DisplayStyle.Flex;
        }

        /// <summary>Adds a button for <paramref name="entry"/>.</summary>
        public void Add(RailEntry entry)
        {
            var button = new VisualElement { focusable = false };
            button.AddToClassList("pl-rail__button");

            var icon = new Icon(entry.Icon, 20f);
            button.Add(icon);

            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("pl-rail__mark");
            button.Add(mark);

            var badge = new Label { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("pl-rail__badge");
            button.Add(badge);

            button.RegisterCallback<PointerEnterEvent>(_ =>
            {
                button.AddToClassList("pl-rail__button--hover");
                icon.MarkDirtyRepaint();
                ShowTip(entry, button);
            });
            button.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                button.RemoveFromClassList("pl-rail__button--hover");
                icon.MarkDirtyRepaint();
                Tip.style.display = DisplayStyle.None;
            });
            button.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                entry.Toggle?.Invoke();
                e.StopPropagation();
            });

            buttons.Add(button);
            items.Add((entry, button, mark, badge, icon));
        }

        /// <summary>A rail entry for a window on the shared shell.</summary>
        public static RailEntry For(Window window, string icon, Func<int> badge = null) => new RailEntry
        {
            Label = window.Spec.Title,
            Icon = icon,
            Hotkey = window.Spec.Hotkey,
            IsOpen = () => window.IsOpen,
            Toggle = () => WindowManager.Toggle(window),
            Badge = badge,
        };

        /// <summary>Updates open marks and badges; called each frame by the HUD.</summary>
        public void Refresh()
        {
            foreach (var (entry, button, _, badge, icon) in items)
            {
                var open = entry.IsOpen?.Invoke() ?? false;
                if (button.ClassListContains("pl-rail__button--open") != open)
                {
                    button.EnableInClassList("pl-rail__button--open", open);
                    icon.MarkDirtyRepaint();
                }
                var n = entry.Badge?.Invoke() ?? 0;
                var text = n <= 0 ? "" : n > 99 ? "99+" : n.ToString();
                if (badge.text != text) badge.text = text;
                badge.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        static string KeyName(Key key) => key switch
        {
            Key.Backquote => "`",
            Key.Escape => "Esc",
            _ => key.ToString().ToUpperInvariant(),
        };
    }
}
