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
    /// camera's slow drift. When the player enters, the camera walks up to
    /// the door, the door creaks open on its hinge into the dark house, and
    /// the camera steps through into the dark.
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

        [Header("Door")]
        [Tooltip("Where the door hangs: it turns about this point's up axis. Its own rotation is never changed.")]
        [SerializeField] Transform doorHinge;
        [Tooltip("Everything that swings with the door: the leaf, its panel and pane, the knob, the wreath.")]
        [SerializeField] Transform[] doorLeaf;
        [Tooltip("How far the door swings open, in degrees about the hinge. Negative swings it into the house.")]
        [SerializeField] float doorOpenAngle = -105f;
        [Tooltip("How loud the door's creak is. It should be barely there.")]
        [Range(0f, 1f)] [SerializeField] float creakVolume = 0.16f;

        [Header("Critters")]
        [Tooltip("Moths that circle the lantern. Where they sit in the scene doesn't matter.")]
        [SerializeField] Transform[] moths;
        [Tooltip("Fireflies that drift and blink from where they are placed.")]
        [SerializeField] Renderer[] fireflies;

        [Header("Camera")]
        [Tooltip("Where the camera rests, and what it looks at, while the menu is up.")]
        [SerializeField] Transform cameraRest;
        [SerializeField] Transform cameraLook;
        [Tooltip("In front of the door, on its centre line: the walk bends toward this so it comes in square to the door. Push Look steers the view the same way.")]
        [SerializeField] Transform cameraPush;
        [SerializeField] Transform cameraPushLook;
        [Tooltip("Where the camera ends up inside the dark house, and what it looks at, as the screen goes dark.")]
        [SerializeField] Transform cameraInside;
        [SerializeField] Transform cameraInsideLook;
        [SerializeField] float fieldOfView = 38f;

        Camera view;
        Vector3 savedPosition;
        Quaternion savedRotation;
        float savedFov;
        Vector3[] mothSeeds;
        float push;   // 0 at rest, 1 when the camera is inside the house
        Vector3[] leafPositions;      // each door part's pose relative to the hinge, door shut
        Quaternion[] leafRotations;
        AudioSource creak;
        float doorShown = -1f;        // the door angle last set, or -1 for none yet

        // The walk in is one unbroken move along a curve from the rest mark
        // to the inside mark, bending toward the door mark so that it comes
        // in square to the door and passes straight through the middle. It starts gently and
        // keeps walking into the dark (the fade hides the end). The door
        // swings open, as parts of Push, while the camera closes in on it.
        const float EaseIn = 0.35f;   // the part of Push spent getting up to walking pace
        const float DoorStart = 0.32f, DoorEnd = 0.74f;
        const int PathSteps = 48;     // samples along the curve, to walk it at an even pace
        LanternFlicker.Burst burst;   // the stutter playing now, or null
        float nextBurst;              // Time.time of the next stutter

        /// <summary>How long the whole walk-in takes, in seconds, from Enter to the dark.</summary>
        public const float WalkInSeconds = 3.2f;

        /// <summary>
        /// How far through the walk-in the player is, 0 to 1: up to the door,
        /// the door opening, and through it into the dark.
        /// </summary>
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

            if (doorHinge != null)
            {
                leafPositions = new Vector3[doorLeaf.Length];
                leafRotations = new Quaternion[doorLeaf.Length];
                var inverse = Quaternion.Inverse(doorHinge.rotation);
                for (var i = 0; i < doorLeaf.Length; i++)
                {
                    if (doorLeaf[i] == null) continue;
                    leafPositions[i] = inverse * (doorLeaf[i].position - doorHinge.position);
                    leafRotations[i] = inverse * doorLeaf[i].rotation;
                }
            }
        }

        // Swings the door, 0 shut to 1 open, creaking as it starts to move.
        void ShowDoor(float open)
        {
            if (Mathf.Approximately(open, doorShown)) return;
            if (open > 0f && doorShown <= 0f) Creak();
            doorShown = open;
            if (doorHinge == null) return;
            var turn = doorHinge.rotation * Quaternion.Euler(0f, doorOpenAngle * open, 0f);
            for (var i = 0; i < doorLeaf.Length; i++)
            {
                if (doorLeaf[i] == null) continue;
                doorLeaf[i].SetPositionAndRotation(doorHinge.position + turn * leafPositions[i], turn * leafRotations[i]);
            }
        }

        void Creak()
        {
            if (creakVolume <= 0f) return;
            if (creak == null)
            {
                creak = gameObject.AddComponent<AudioSource>();
                creak.playOnAwake = false;
                creak.spatialBlend = 0f;
            }
            if (creak.clip != null) Destroy(creak.clip);
            creak.clip = DoorCreak.Make((DoorEnd - DoorStart) * WalkInSeconds);
            creak.volume = creakVolume;
            creak.Play();
        }

        static float Part(float t, float from, float to) => Mathf.Clamp01((t - from) / (to - from));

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
            // The door: a quick start as the latch gives, then it slows as it swings wide.
            var door = 1f - Mathf.Pow(1f - Part(push, DoorStart, DoorEnd), 3f);
            ShowDoor(door);

            if (view == null) return;
            // A slow, hand-held drift, so the scene feels alive without pulling the eye.
            var time = Time.time;
            var drift = transform.TransformVector(new Vector3(Mathf.Sin(time * 0.13f) * 0.18f, Mathf.Sin(time * 0.21f) * 0.06f, 0f));
            if (push <= 0f)
            {
                var still = cameraRest.position + drift;
                view.transform.SetPositionAndRotation(still, Quaternion.LookRotation(cameraLook.position - still));
                return;
            }

            var inside = cameraInside != null ? cameraInside.position : cameraPush.position;
            var insideLook = cameraInsideLook != null ? cameraInsideLook.position : cameraPushLook.position;
            var rest = cameraRest.position + drift * (1f - push);
            Vector3[] spots = { rest, Vector3.Lerp(rest, cameraPush.position, 0.5f), cameraPush.position, inside };
            Vector3[] looks = { cameraLook.position, Vector3.Lerp(cameraLook.position, cameraPushLook.position, 0.5f), cameraPushLook.position, insideLook };

            // How far along the walk, by distance: up to pace, then a steady walk.
            var t = Mathf.Clamp01(push);
            var walked = (t < EaseIn ? t * t / (2f * EaseIn) : t - EaseIn / 2f) / (1f - EaseIn / 2f);
            var along = AlongPath(spots, walked);
            var at = Curve(spots, along);
            var look = Curve(looks, along);
            view.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
        }

        // A smooth curve (cubic Bezier) from the first point to the last, pulled toward the middle two; u from 0 to 1.
        static Vector3 Curve(Vector3[] p, float u)
        {
            var v = 1f - u;
            return v * v * v * p[0] + 3f * v * v * u * p[1] + 3f * v * u * u * p[2] + u * u * u * p[3];
        }

        // The curve position u that is the given share of the way along the curve by distance, so the walk keeps an even pace.
        static float AlongPath(Vector3[] points, float share)
        {
            var lengths = new float[PathSteps + 1];
            var previous = points[0];
            for (var k = 1; k <= PathSteps; k++)
            {
                var p = Curve(points, (float)k / PathSteps);
                lengths[k] = lengths[k - 1] + Vector3.Distance(previous, p);
                previous = p;
            }
            var target = Mathf.Clamp01(share) * lengths[PathSteps];
            for (var k = 1; k <= PathSteps; k++)
            {
                if (lengths[k] < target) continue;
                var piece = lengths[k] - lengths[k - 1];
                var f = piece > 0f ? (target - lengths[k - 1]) / piece : 0f;
                return (k - 1 + f) / PathSteps;
            }
            return 1f;
        }

        void OnDestroy()
        {
            if (buzz != null && buzz.clip != null) Destroy(buzz.clip);
            if (creak != null && creak.clip != null) Destroy(creak.clip);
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
            if (cameraInside != null && cameraInsideLook != null)
            {
                Gizmos.color = new Color(1f, 0.35f, 0.25f);
                Gizmos.DrawWireSphere(cameraInside.position, 0.1f);
                Gizmos.DrawLine(cameraInside.position, cameraInsideLook.position);
            }
            if (doorHinge != null)
            {
                Gizmos.color = new Color(0.6f, 0.9f, 1f);
                Gizmos.DrawLine(doorHinge.position, doorHinge.position + doorHinge.up * 2.2f);
            }
        }
    }
}
