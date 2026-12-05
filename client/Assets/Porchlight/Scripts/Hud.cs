using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Shared state for the placeholder IMGUI windows, including the UI scale.
    ///
    /// Every OnGUI starts with <see cref="BeginGUI"/>, which scales all
    /// drawing by <see cref="Scale"/>. Inside OnGUI, lay out against
    /// <see cref="Width"/> and <see cref="Height"/> rather than
    /// <see cref="Screen"/>, and turn Input System pointer positions into
    /// GUI positions with <see cref="ToGui"/>.
    /// </summary>
    public static class Hud
    {
        const string ScalePref = "ui_scale";
        const float ReferenceHeight = 1080f;
        public const float MinScale = 0.5f, MaxScale = 4f;

        static float? setting;

        /// <summary>True while an IMGUI or UI Toolkit text field has keyboard focus or the console is open, so typing doesn't move the player or toggle windows.</summary>
        public static bool Typing => GUIUtility.keyboardControl != 0 || DevTools.DevConsole.IsOpen || UI.UiRoot.TextFocused;

        /// <summary>The chosen UI scale, or 0 for automatic. Saved between sessions.</summary>
        public static float ScaleSetting
        {
            get => setting ??= PlayerPrefs.GetFloat(ScalePref, 0f);
            set
            {
                setting = value <= 0f ? 0f : Mathf.Clamp(value, MinScale, MaxScale);
                PlayerPrefs.SetFloat(ScalePref, setting.Value);
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// Automatic scale: 1 at 1080p and below, growing with the window's
        /// height in quarter steps (2 at 4K).
        /// </summary>
        public static float AutoScale => Mathf.Max(1f, Mathf.Round(Screen.height / ReferenceHeight * 4f) / 4f);

        /// <summary>How much the UI is scaled right now.</summary>
        public static float Scale => ScaleSetting > 0f ? ScaleSetting : AutoScale;

        /// <summary>The screen's width in scaled UI units.</summary>
        public static float Width => Screen.width / Scale;

        /// <summary>The screen's height in scaled UI units.</summary>
        public static float Height => Screen.height / Scale;

        /// <summary>Applies the UI scale. Call first in every OnGUI.</summary>
        public static void BeginGUI()
        {
            var s = Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
        }

        /// <summary>Moves a window back inside the screen, keeping its size, so a larger scale can't push it out of reach.</summary>
        public static Rect KeepOnScreen(Rect r)
        {
            r.x = Mathf.Clamp(r.x, 0f, Mathf.Max(0f, Width - r.width));
            r.y = Mathf.Clamp(r.y, 0f, Mathf.Max(0f, Height - r.height));
            return r;
        }

        /// <summary>A screen position (pixels, origin bottom-left) as a scaled GUI position (origin top-left).</summary>
        public static Vector2 ToGui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y) / Scale;
    }
}
