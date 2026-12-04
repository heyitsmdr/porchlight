using UnityEngine;
using UnityEngine.InputSystem;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// Turns raw mouse input into the game's gestures, once per frame, before
    /// anything reads them:
    /// - a quick right-click release without moving opens a context menu;
    /// - holding or dragging right-click moves the camera;
    /// - a left click selects, and a left double-click interacts.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PointerGestures : MonoBehaviour
    {
        [SerializeField] float tapMaxSeconds = 0.25f;
        [SerializeField] float tapMaxPixels = 6f;
        [SerializeField] float doubleClickSeconds = 0.3f;

        float rightDownTime;
        Vector2 rightDownPos;
        float lastLeftClickTime = -1f;
        Vector2 lastLeftClickPos;

        public Vector2 Position { get; private set; }
        public Vector2 Delta { get; private set; }
        public float Scroll { get; private set; }

        /// <summary>Right button is held as a camera drag (not a potential tap).</summary>
        public bool CameraDragging { get; private set; }

        /// <summary>Right button was tapped this frame: open a context menu.</summary>
        public bool ContextTap { get; private set; }

        public bool LeftClick { get; private set; }
        public bool LeftDoubleClick { get; private set; }

        void Update()
        {
            ContextTap = LeftClick = LeftDoubleClick = false;
            Delta = Vector2.zero;
            Scroll = 0f;

            var mouse = Mouse.current;
            if (mouse == null) return;

            Position = mouse.position.ReadValue();
            Delta = mouse.delta.ReadValue();
            Scroll = mouse.scroll.ReadValue().y;
            var now = Time.unscaledTime;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                rightDownTime = now;
                rightDownPos = Position;
                CameraDragging = false;
            }
            if (mouse.rightButton.isPressed && !CameraDragging &&
                (now - rightDownTime > tapMaxSeconds || (Position - rightDownPos).magnitude > tapMaxPixels))
            {
                CameraDragging = true;
            }
            if (mouse.rightButton.wasReleasedThisFrame)
            {
                ContextTap = !CameraDragging;
                CameraDragging = false;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                LeftClick = true;
                if (now - lastLeftClickTime <= doubleClickSeconds &&
                    (Position - lastLeftClickPos).magnitude <= tapMaxPixels)
                {
                    LeftDoubleClick = true;
                    lastLeftClickTime = -1f; // a third click starts over
                }
                else
                {
                    lastLeftClickTime = now;
                    lastLeftClickPos = Position;
                }
            }
        }
    }
}
