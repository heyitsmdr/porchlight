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
        bool rightOnUi;   // the right button went down over UI, so this press is not a gesture
        float lastLeftClickTime = -1f;
        Vector2 lastLeftClickPos;

        public Vector2 Position { get; private set; }
        public Vector2 Delta { get; private set; }
        public float Scroll { get; private set; }

        /// <summary>The pointer is over a UI Toolkit window, so the world should ignore it.</summary>
        public bool OverUi { get; private set; }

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
            // Clicks and scrolling over UI Toolkit windows belong to the UI,
            // not the world. A camera drag that started in the world carries on.
            OverUi = UI.UiRoot.IsPointerOver(Position);
            Scroll = OverUi ? 0f : mouse.scroll.ReadValue().y;
            var now = Time.unscaledTime;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                rightOnUi = OverUi;
                rightDownTime = now;
                rightDownPos = Position;
                CameraDragging = false;
            }
            if (rightOnUi)
            {
                if (mouse.rightButton.wasReleasedThisFrame) rightOnUi = false;
            }
            else if (mouse.rightButton.isPressed && !CameraDragging &&
                (now - rightDownTime > tapMaxSeconds || (Position - rightDownPos).magnitude > tapMaxPixels))
            {
                CameraDragging = true;
            }
            else if (mouse.rightButton.wasReleasedThisFrame)
            {
                ContextTap = !CameraDragging;
                CameraDragging = false;
            }

            if (mouse.leftButton.wasPressedThisFrame && !OverUi)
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
