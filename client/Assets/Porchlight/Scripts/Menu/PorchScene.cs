using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client.Menu
{
    /// <summary>
    /// Brings the main menu's porch to life. The porch itself is the
    /// <c>MainMenu</c> scene (Scenes/MainMenu.unity), made by hand in the
    /// Editor; this component sits on its root and only animates what the
    /// scene holds: the lantern's flicker and occasional stutter (with its
    /// buzz), moths around the lantern, fireflies in the yard, and the
    /// camera's slow drift and walk toward the door when the player enters.
    ///
    /// The scene has no camera of its own. <see cref="MainMenu"/> loads the
    /// scene and calls <see cref="Bind"/> with the game's camera, which this
    /// moves between the camera marks and puts back when the scene unloads.
    /// Cosmetic only.
    /// </summary>
    public sealed class PorchScene : MonoBehaviour
    {
        [Header("Lantern")]
        [Tooltip("The lantern's point light. Its intensity is set every frame from Lamp Brightness.")]
        [SerializeField] Light lamp;
        [Tooltip("Renderers whose glow flickers with the lamp: the lantern model's parts.")]
        [SerializeField] Renderer[] lanternGlass;
        [Tooltip("Plays the buzz when the bulb stutters.")]
        [SerializeField] AudioSource buzz;
        [SerializeField] float lampBrightness = 2.6f;
        [SerializeField] float lampGlow = 2.4f;

        [Header("Critters")]
        [Tooltip("Moths that circle the lantern. Where they sit in the scene doesn't matter.")]
        [SerializeField] Transform[] moths;
        [Tooltip("Fireflies that drift and blink from where they are placed.")]
        [SerializeField] Renderer[] fireflies;

        [Header("Camera")]
        [Tooltip("Where the camera rests, and what it looks at, while the menu is up.")]
        [SerializeField] Transform cameraRest;
        [SerializeField] Transform cameraLook;
        [Tooltip("Where the camera ends up, and what it looks at, as the player walks in.")]
        [SerializeField] Transform cameraPush;
        [SerializeField] Transform cameraPushLook;
        [SerializeField] float fieldOfView = 38f;

        Camera view;
        Vector3 savedPosition;
        Quaternion savedRotation;
        float savedFov;
        Vector3[] mothSeeds;
        float push;   // 0 at rest, 1 when the camera has eased in toward the door
        LanternFlicker.Burst burst;   // the stutter playing now, or null
        float nextBurst;              // Time.time of the next stutter

        /// <summary>Eases the camera toward the door, 0 to 1, for the walk-in when the player enters.</summary>
        public float Push { set => push = Mathf.Clamp01(value); }

        /// <summary>Takes over <paramref name="camera"/> until this scene unloads.</summary>
        public void Bind(Camera camera)
        {
            view = camera;
            savedPosition = camera.transform.position;
            savedRotation = camera.transform.rotation;
            savedFov = camera.fieldOfView;
            camera.fieldOfView = fieldOfView;
            if (FindAnyObjectByType<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();
            LateUpdate();
        }

        void Awake()
        {
            mothSeeds = new Vector3[moths.Length];
            for (var i = 0; i < moths.Length; i++)
                mothSeeds[i] = new Vector3(Random.value * 100f, 0.28f + 0.1f * i, (i % 2 == 0 ? 1f : -1f) * (1.6f + 0.5f * i));
            nextBurst = Time.time + Random.Range(2.5f, 4f);
        }

        void Update()
        {
            var time = Time.time;

            // The lantern breathes a little, like a warm bulb on old wiring,
            // and now and then it stutters, with a faint buzz to match.
            var flicker = 1f + 0.05f * (Mathf.PerlinNoise(time * 2.3f, 0f) - 0.5f) + 0.02f * Mathf.Sin(time * 11f);
            if (burst == null && time >= nextBurst && push <= 0f)
            {
                burst = LanternFlicker.Burst.Make(time);
                if (buzz != null)
                {
                    if (buzz.clip != null) Destroy(buzz.clip);
                    buzz.clip = burst.Sound();
                    buzz.Play();
                }
            }
            if (burst != null)
            {
                flicker *= burst.Brightness(time);
                if (burst.Over(time)) { burst = null; nextBurst = time + Random.Range(7f, 15f); }
            }
            if (lamp != null) lamp.intensity = lampBrightness * flicker;
            foreach (var r in lanternGlass) if (r != null) Art.SetGlow(r, lampGlow * flicker);

            // Moths loop around the lantern on wobbly orbits.
            var centre = transform.InverseTransformPoint(lamp != null ? lamp.transform.position : transform.position) + new Vector3(0f, 0.1f, -0.25f);
            for (var i = 0; i < moths.Length; i++)
            {
                var s = mothSeeds[i];
                var a = time * s.z + s.x;
                var r = s.y + 0.08f * Mathf.Sin(time * 3.1f + s.x);
                var bob = 0.12f * Mathf.Sin(time * 2.2f + s.x * 1.7f);
                moths[i].localPosition = centre + new Vector3(Mathf.Cos(a) * r, bob, Mathf.Sin(a) * r * 0.7f + 0.15f);
                moths[i].localRotation = Quaternion.Euler(Mathf.Sin(time * 40f + i) * 35f, -a * Mathf.Rad2Deg, 0f);
            }

            // Fireflies drift and blink on their own slow rhythms.
            for (var i = 0; i < fireflies.Length; i++)
            {
                var f = fireflies[i];
                var blink = Mathf.Clamp01(Mathf.Sin(time * (0.7f + 0.13f * i) + i * 2.1f) * 2.5f - 1.4f);
                f.enabled = blink > 0.01f;
                Shapes.SetColor(f, new Color(1.6f, 1.9f, 0.6f) * (3f * blink));
                f.transform.localPosition += new Vector3(
                    Mathf.PerlinNoise(time * 0.3f, i) - 0.5f, (Mathf.PerlinNoise(i, time * 0.3f) - 0.5f) * 0.5f, 0f) * (Time.deltaTime * 0.4f);
            }
        }

        void LateUpdate()
        {
            if (view == null) return;
            // A slow, hand-held drift, so the scene feels alive without pulling the eye.
            var time = Time.time;
            var drift = transform.TransformVector(new Vector3(Mathf.Sin(time * 0.13f) * 0.18f, Mathf.Sin(time * 0.21f) * 0.06f, 0f));
            var eased = Mathf.SmoothStep(0f, 1f, push);
            var at = Vector3.Lerp(cameraRest.position + drift, cameraPush.position, eased);
            var look = Vector3.Lerp(cameraLook.position, cameraPushLook.position, eased);
            view.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
        }

        void OnDestroy()
        {
            if (buzz != null && buzz.clip != null) Destroy(buzz.clip);
            if (view == null) return;
            view.transform.SetPositionAndRotation(savedPosition, savedRotation);
            view.fieldOfView = savedFov;
        }

        void OnDrawGizmos()
        {
            // Show the camera marks in the Scene view.
            if (cameraRest != null && cameraLook != null)
            {
                Gizmos.color = new Color(1f, 0.8f, 0.4f);
                Gizmos.DrawWireSphere(cameraRest.position, 0.15f);
                Gizmos.DrawLine(cameraRest.position, cameraLook.position);
            }
            if (cameraPush != null && cameraPushLook != null)
            {
                Gizmos.color = new Color(1f, 0.5f, 0.3f);
                Gizmos.DrawWireSphere(cameraPush.position, 0.12f);
                Gizmos.DrawLine(cameraPush.position, cameraPushLook.position);
            }
        }
    }
}
