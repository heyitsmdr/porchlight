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
        public string Theme;              // the system colour, a pl-sys--<theme> class in Porchlight.uss; null for the default
        public Key Hotkey = Key.None;     // shown in the hover label; the window or feature handles the key itself
        public Key AltHotkey = Key.None;  // a second key, shown after the first
        public Func<bool> IsOpen;         // marks the button while its window is open
        public Action Toggle;
        public Func<int> Badge;           // a count to show on the button, such as unread letters; 0 for none
        public Func<bool> Visible;        // whether the button shows, such as the house only while inside; null for always
    }

    /// <summary>
    /// The launcher attached to the left edge of the screen: a round button
    /// per window in that window's system colour, with a hover label and
    /// hotkey, a ring while the window is open and a badge for things
    /// waiting. Its width is kept clear of windows.
    /// </summary>
    public sealed class Rail : VisualElement
    {
        public const float Width = 64f;

        /// <summary>Space windows keep clear on the left: the rail, which is attached to the screen's edge, and a gap.</summary>
        public const float Inset = Width + 8f;

        readonly VisualElement buttons;
        readonly Label tipLabel, tipKey;

        /// <summary>The hover label, which sits beside the rail: add this to the same layer as the rail.</summary>
        public VisualElement Tip { get; }
        readonly List<(RailEntry entry, VisualElement button, VisualElement mark, Label badge, Icon icon)> items =
            new List<(RailEntry, VisualElement, VisualElement, Label, Icon)>();

        public Rail()
        {
            AddToClassList("pl-rail");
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
            tipKey.text = entry.Hotkey == Key.None ? "" :
                entry.AltHotkey == Key.None ? KeyName(entry.Hotkey) : $"{KeyName(entry.Hotkey)} / {KeyName(entry.AltHotkey)}";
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
            if (!string.IsNullOrEmpty(entry.Theme)) button.AddToClassList("pl-sys--" + entry.Theme);

            var icon = new Icon(entry.Icon, 22f, 2.2f);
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
            Theme = string.IsNullOrEmpty(window.Spec.Theme) ? window.Spec.Id : window.Spec.Theme,
            Hotkey = window.Spec.Hotkey,
            AltHotkey = window.Spec.AltHotkey,
            IsOpen = () => window.IsOpen,
            Toggle = () => WindowManager.Toggle(window),
            Badge = badge,
        };

        /// <summary>Updates open marks and badges; called each frame by the HUD.</summary>
        public void Refresh()
        {
            foreach (var (entry, button, _, badge, icon) in items)
            {
                var visible = entry.Visible?.Invoke() ?? true;
                var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (button.style.display != display)
                {
                    button.style.display = display;
                    if (!visible) Tip.style.display = DisplayStyle.None;
                }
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
