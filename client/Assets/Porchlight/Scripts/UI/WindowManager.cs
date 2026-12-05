using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// Owns every window: registering, opening, closing, focus and z-order,
    /// hotkeys, and saving where each window was left. Features only
    /// register a <see cref="WindowSpec"/> and fill the window's content.
    /// The list of registered windows is what a launcher rail or menu reads.
    /// </summary>
    public static class WindowManager
    {
        const string PositionPref = "ui.window.{0}.pos";

        static readonly List<Window> windows = new List<Window>();
        static VisualElement layer;
        static Window focused;

        static Texture backdrop;

        public static IReadOnlyList<Window> Windows => windows;

        /// <summary>Space kept clear on the left of the screen, for the <see cref="Rail"/>.</summary>
        public static float LeftInset { get; set; }

        /// <summary>Whether any window is open, so the backdrop blur is worth rendering.</summary>
        public static bool AnyOpen => windows.Any(w => w.IsOpen);

        /// <summary>Sets the blurred world texture every window shows behind it, or null for none. See <see cref="BackdropBlur"/>.</summary>
        public static void SetBackdrop(Texture texture)
        {
            backdrop = texture;
            foreach (var w in windows) w.SetBackdrop(texture);
            Frosted.SetBackdrop(texture);
        }

        /// <summary>Raised when a window opens, closes or takes focus.</summary>
        public static event Action<Window> Changed;

        internal static void Attach(VisualElement windowLayer)
        {
            layer = windowLayer;
            windows.Clear();
            Frosted.Reset();
            focused = null;
            LeftInset = 0f;
            Changed = null;
            layer.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                foreach (var w in windows) w.KeepOnScreen();
            });
        }

        /// <summary>Creates a closed window for <paramref name="spec"/>, where it was last left.</summary>
        public static Window Register(WindowSpec spec)
        {
            if (layer == null) throw new InvalidOperationException("Create the UiRoot before registering windows.");
            if (windows.Any(w => w.Spec.Id == spec.Id)) throw new ArgumentException($"A window '{spec.Id}' is already registered.");

            var window = new Window(spec);
            var saved = PlayerPrefs.GetString(string.Format(PositionPref, spec.Id), "");
            if (TryParse(saved, out var pos)) window.MoveTo(pos);
            window.SetBackdrop(backdrop);
            layer.Add(window);
            windows.Add(window);
            return window;
        }

        public static void Open(Window w)
        {
            w.SetOpen(true);
            Focus(w);
            Changed?.Invoke(w);
        }

        public static void Close(Window w)
        {
            if (!w.IsOpen) return;
            w.SetOpen(false);
            if (focused == w)
            {
                focused.SetFocused(false);
                focused = null;
                // Hand focus to the open window nearest the front.
                var next = layer.Children().OfType<Window>().LastOrDefault(x => x.IsOpen);
                if (next != null) Focus(next);
            }
            Changed?.Invoke(w);
        }

        /// <summary>Opens a closed window, brings an open one to the front, and closes it if it is already in front.</summary>
        public static void Toggle(Window w)
        {
            if (!w.IsOpen) Open(w);
            else if (focused != w) Focus(w);
            else Close(w);
        }

        public static void Focus(Window w)
        {
            if (focused == w) return;
            focused?.SetFocused(false);
            focused = w;
            w.BringToFront();
            w.SetFocused(true);
            Changed?.Invoke(w);
        }

        internal static void SavePosition(Window w)
        {
            var p = w.Position;
            PlayerPrefs.SetString(string.Format(PositionPref, w.Spec.Id), $"{Mathf.RoundToInt(p.x)},{Mathf.RoundToInt(p.y)}");
        }

        /// <summary>Runs each frame from <see cref="UiRoot"/>: window hotkeys, unless the player is typing.</summary>
        internal static void Tick()
        {
            var kb = Keyboard.current;
            if (kb == null || Hud.Typing) return;
            foreach (var w in windows)
                if (w.Spec.Hotkey != Key.None && kb[w.Spec.Hotkey].wasPressedThisFrame)
                    Toggle(w);
        }

        static bool TryParse(string s, out Vector2 pos)
        {
            pos = default;
            var parts = s.Split(',');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var x) || !int.TryParse(parts[1], out var y)) return false;
            pos = new Vector2(x, y);
            return true;
        }
    }
}
