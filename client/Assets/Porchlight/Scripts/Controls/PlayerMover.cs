using UnityEngine;
using UnityEngine.InputSystem;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// WASD movement relative to the camera's heading. The character moves
    /// locally at once; LocalPlayerSync reports it to the server.
    /// </summary>
    public sealed class PlayerMover : MonoBehaviour
    {
        [SerializeField] OverheadCamera view;
        [SerializeField] float speed = 4f;
        [SerializeField] float turnSharpness = 12f;

        public void Bind(OverheadCamera overheadCamera) => view = overheadCamera;

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || Hud.Typing) return;

            var input = Vector2.zero;
            if (keyboard.wKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed) input.y -= 1f;
            if (keyboard.dKey.isPressed) input.x += 1f;
            if (keyboard.aKey.isPressed) input.x -= 1f;
            if (input == Vector2.zero) return;

            var heading = Quaternion.Euler(0f, view != null ? view.Yaw : 0f, 0f);
            var move = heading * new Vector3(input.x, 0f, input.y).normalized;
            transform.position += move * (speed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(move),
                1f - Mathf.Exp(-turnSharpness * Time.deltaTime));
        }
    }
}
