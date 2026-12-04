using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Shared state for the placeholder IMGUI windows.
    /// </summary>
    public static class Hud
    {
        /// <summary>True while a text field has keyboard focus, so typing doesn't move the player or toggle windows.</summary>
        public static bool Typing => GUIUtility.keyboardControl != 0;
    }
}
