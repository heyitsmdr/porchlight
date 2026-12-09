using UnityEngine;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// Overhead camera that follows a target. Dragging with the right mouse
    /// button turns it around the target; the scroll wheel zooms.
    /// </summary>
    public sealed class OverheadCamera : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField] PointerGestures gestures;
        [SerializeField] float distance = 9f;
        [SerializeField] float minDistance = 4f;
        [SerializeField] float maxDistance = 30f;
        [SerializeField] float pitch = 40f;
        [SerializeField] float minPitch = 25f;
        [SerializeField] float maxPitch = 85f;
        [SerializeField] float yaw;
        [SerializeField] float degreesPerPixel = 0.25f;
        [SerializeField] float zoomPerScroll = 0.1f;
        [SerializeField] float followSharpness = 10f;

        Vector3 focus;

        /// <summary>The camera's heading, for moving relative to the view.</summary>
        public float Yaw => yaw;

        /// <summary>What the camera follows: the player's character, or the house they are in.</summary>
        public Transform Target
        {
            get => target;
            set => target = value;
        }

        /// <summary>Turns the camera to look along a heading, in degrees clockwise from +z.</summary>
        public void Face(float heading) => yaw = heading;

        /// <summary>
        /// Turns the camera to look the way <paramref name="character"/>
        /// faces, from behind it, and puts it on its target at once rather
        /// than gliding there (entering the world).
        /// </summary>
        public void FaceBehind(Transform character)
        {
            yaw = character.eulerAngles.y;
            if (target != null) focus = target.position;
        }

        public void Bind(Transform followTarget, PointerGestures pointerGestures)
        {
            target = followTarget;
            gestures = pointerGestures;
            if (target != null) focus = target.position;
        }

        void LateUpdate()
        {
            if (gestures != null)
            {
                if (gestures.CameraDragging)
                {
                    yaw += gestures.Delta.x * degreesPerPixel;
                    pitch = Mathf.Clamp(pitch - gestures.Delta.y * degreesPerPixel, minPitch, maxPitch);
                }
                if (gestures.Scroll != 0f)
                {
                    distance *= 1f - Mathf.Sign(gestures.Scroll) * zoomPerScroll;
                    distance = Mathf.Clamp(distance, minDistance, maxDistance);
                }
            }

            if (target != null)
                focus = Vector3.Lerp(focus, target.position, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));

            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
        }
    }
}
