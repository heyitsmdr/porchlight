using System;
using System.Collections.Generic;
using Porchlight.Client.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// The game's right-click menu, for things in the world and in windows
    /// alike: the thing's name as a header, then a row per option. Rows with
    /// an action are buttons; rows without one are notes. Only one menu is
    /// open at a time. Its rows are rebuilt from the caller every frame, so
    /// countdowns and counts stay live. A click anywhere outside it, or Esc,
    /// closes it.
    /// </summary>
    public static class PopupMenu
    {
        static VisualElement menu;
        static Label title;
        static VisualElement rows;
        static Action<List<MenuOption>> build;
        static Action onClose;
        static int openFrame;
        static readonly List<MenuOption> options = new List<MenuOption>();
        static string shape = ""; // which rows are buttons, to tell when they must be rebuilt

        /// <summary>Whoever opened the menu that is open now, or null when none is.</summary>
        public static object Owner { get; private set; }

        public static bool IsOpen => menu != null;

        /// <summary>
        /// Opens a menu at a screen position (pixels, origin bottom-left, as
        /// the Input System reports it), replacing any open menu. Opening it
        /// with no rows does nothing.
        /// </summary>
        public static void OpenAtScreen(object owner, string heading, Action<List<MenuOption>> fill, Vector2 screen,
            string themeClass = null, Action closed = null)
        {
            var panel = UiRoot.Root?.panel;
            if (panel == null) return;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            Open(owner, heading, fill, p, themeClass, closed);
        }

        /// <summary>Opens a menu at a panel position, as UI Toolkit pointer events give it.</summary>
        public static void Open(object owner, string heading, Action<List<MenuOption>> fill, Vector2 position,
            string themeClass = null, Action closed = null)
        {
            Close();
            options.Clear();
            fill(options);
            if (options.Count == 0 || UiRoot.OverlayLayer == null) return;

            Owner = owner;
            build = fill;
            onClose = closed;
            openFrame = Time.frameCount;

            menu = new VisualElement();
            menu.AddToClassList("pl-ctx");
            menu.AddToClassList("pl-ctx--hidden");
            if (!string.IsNullOrEmpty(themeClass)) menu.AddToClassList(themeClass);
            // The panel and its shadow are an empty box behind the rows, like
            // a window's, so the shadow's filter doesn't soften the text.
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.AddToClassList("pl-ctx__body");
            menu.Add(body);
            title = new Label(heading);
            title.AddToClassList("pl-ctx__title");
            menu.Add(title);
            rows = new VisualElement();
            menu.Add(rows);
            Rebuild();

            menu.style.left = position.x;
            menu.style.top = position.y;
            // Keep it on screen once it knows its size, then let it pop in.
            menu.RegisterCallback<GeometryChangedEvent>(_ => KeepOnScreen());
            UiRoot.OverlayLayer.Add(menu);
            menu.schedule.Execute(() => menu?.RemoveFromClassList("pl-ctx--hidden"));
        }

        public static void Close()
        {
            if (menu == null) return;
            menu.RemoveFromHierarchy();
            menu = null;
            build = null;
            Owner = null;
            var closed = onClose;
            onClose = null;
            closed?.Invoke();
        }

        /// <summary>Runs each frame from <see cref="UiRoot"/>: live rows, and closing on Esc or a click outside.</summary>
        internal static void Tick()
        {
            if (menu == null) return;
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }
            var mouse = Mouse.current;
            if (Time.frameCount != openFrame && mouse != null &&
                (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) &&
                !Contains(mouse.position.ReadValue()))
            {
                Close();
                return;
            }
            options.Clear();
            build(options);
            if (options.Count == 0) Close();
            else Rebuild();
        }

        /// <summary>Whether a screen position is over the open menu.</summary>
        public static bool Contains(Vector2 screen)
        {
            var panel = menu?.panel;
            if (panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            return menu.worldBound.Contains(p);
        }

        // Rows are made again only when which of them are buttons changes;
        // otherwise their text is updated in place, so a button being
        // pressed isn't swapped out under the pointer.
        static void Rebuild()
        {
            var next = "";
            foreach (var o in options) next += o.Action != null ? 'b' : 'n';
            if (next != shape || rows.childCount != options.Count)
            {
                shape = next;
                rows.Clear();
                for (var i = 0; i < options.Count; i++)
                {
                    var index = i;
                    if (options[i].Action == null)
                    {
                        var note = new Label();
                        note.AddToClassList("pl-ctx__note");
                        rows.Add(note);
                        continue;
                    }
                    var b = new Button(() => Choose(index));
                    b.AddToClassList("pl-btn");
                    b.AddToClassList("pl-ctx__item");
                    rows.Add(b);
                }
            }
            for (var i = 0; i < options.Count; i++)
            {
                var text = options[i].Label;
                switch (rows[i])
                {
                    case Button b when b.text != text: b.text = text; break;
                    case Label l when l.text != text: l.text = text; break;
                }
            }
        }

        static void Choose(int index)
        {
            if (index >= options.Count) return;
            var action = options[index].Action;
            Close();
            action?.Invoke();
        }

        static void KeepOnScreen()
        {
            if (menu?.parent == null) return;
            var area = menu.parent.layout;
            var size = menu.layout.size;
            var left = Mathf.Max(0f, Mathf.Min(menu.resolvedStyle.left, area.width - size.x - 4f));
            var top = Mathf.Max(0f, Mathf.Min(menu.resolvedStyle.top, area.height - size.y - 4f));
            if (!Mathf.Approximately(left, menu.resolvedStyle.left)) menu.style.left = left;
            if (!Mathf.Approximately(top, menu.resolvedStyle.top)) menu.style.top = top;
        }
    }
}
