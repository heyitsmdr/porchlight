using Porchlight.Client.Animation;
using Porchlight.Client.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// WASD movement relative to the camera's heading, Shift held to run,
    /// and Space to jump.
    /// The character moves locally at once; LocalPlayerSync reports it to
    /// the server. A jump is only an animation: the character stays on the
    /// ground as far as the game is concerned.
    /// </summary>
    public sealed class PlayerMover : MonoBehaviour
    {
        [SerializeField] OverheadCamera view;
        [SerializeField] float speed = 4f;
        [SerializeField] float runSpeed = 7f;   // under the server's limit (maxSpeed in sim/residents.go)
        [SerializeField] float turnSharpness = 12f;

        CharacterView character;

        /// <summary>
        /// Where WASD points this frame, on the ground relative to the camera,
        /// as a unit vector; zero when no key is held. It is set even while
        /// <see cref="Frozen"/>, so holding a key inside the house can walk
        /// the character back out.
        /// </summary>
        public Vector3 Intent { get; private set; }

        /// <summary>While this returns true the character doesn't move or jump (inside a house, or going in).</summary>
        public System.Func<bool> Frozen;

        public void Bind(OverheadCamera overheadCamera, CharacterView characterView)
        {
            view = overheadCamera;
            character = characterView;
        }

        void Update()
        {
            Intent = Vector3.zero;
            var keyboard = Keyboard.current;
            if (keyboard == null || Hud.Typing) return;
            var frozen = Frozen?.Invoke() ?? false;

            if (!frozen && keyboard.spaceKey.wasPressedThisFrame && character != null) character.Play(CharacterActions.Jump);

            var input = Vector2.zero;
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            if (input == Vector2.zero) return;

            var heading = Quaternion.Euler(0f, view != null ? view.Yaw : 0f, 0f);
            var move = heading * new Vector3(input.x, 0f, input.y).normalized;
            Intent = move;
            if (frozen) return;
            var running = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            transform.position += move * ((running ? runSpeed : speed) * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(move),
                1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
        }
    }
}
