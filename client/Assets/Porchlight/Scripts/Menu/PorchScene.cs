using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client.Menu
{
    /// <summary>
    /// The main menu's backdrop: the front porch of a house at night, lit by
    /// one porch lantern. Built from placeholder shapes and the lantern and
    /// mailbox models, far from the neighborhood, and destroyed when the
    /// player enters the game. It moves the camera itself, with a slow
    /// drift, and puts it back when it is destroyed. Cosmetic only.
    /// </summary>
    public sealed class PorchScene : MonoBehaviour
    {
        // Out of the way of any neighborhood map.
        static readonly Vector3 Origin = new Vector3(0f, -200f, 0f);

        static readonly Color Siding = new Color(0.78f, 0.66f, 0.52f);
        static readonly Color SidingShadow = new Color(0.66f, 0.54f, 0.42f);
        static readonly Color Trim = new Color(0.95f, 0.9f, 0.8f);
        static readonly Color DoorRed = new Color(0.58f, 0.2f, 0.17f);
        static readonly Color Brass = new Color(0.9f, 0.7f, 0.32f);
        static readonly Color Deck = new Color(0.55f, 0.38f, 0.25f);
        static readonly Color DeckGap = new Color(0.36f, 0.24f, 0.16f);
        static readonly Color Ceiling = new Color(0.7f, 0.6f, 0.48f);
        static readonly Color Grass = new Color(0.16f, 0.27f, 0.17f);
        static readonly Color Mat = new Color(0.45f, 0.5f, 0.32f);
        static readonly Color Pot = new Color(0.76f, 0.4f, 0.26f);
        static readonly Color Leaves = new Color(0.3f, 0.55f, 0.3f);
        static readonly Color Bench = new Color(0.42f, 0.55f, 0.6f);
        static readonly Color Glass = new Color(0.22f, 0.25f, 0.3f);
        static readonly Color WindowLight = new Color(1f, 0.6f, 0.28f);
        static readonly Color LampWarm = new Color(1f, 0.74f, 0.44f);

        // Where things are, in the porch's own space: the wall runs along x
        // at z = 0 and faces +z, and the deck's top is y = 0.
        static readonly Vector3 LanternAt = new Vector3(1.55f, 1.95f, 0f);
        static readonly Vector3 CameraAt = new Vector3(-0.9f, 1.25f, 6.2f);
        static readonly Vector3 LookAt = new Vector3(0.55f, 1.35f, 0.6f);

        const float LampBrightness = 2.6f;
        const float LampGlow = 2.4f;

        Camera view;
        Vector3 savedPosition;
        Quaternion savedRotation;
        float savedFov;
        Light lamp;
        Renderer[] lanternGlass;
        Transform[] moths;
        Vector3[] mothSeeds;
        Renderer[] fireflies;
        Material fireflyMaterial;
        float push;   // 0 at rest, 1 when the camera has eased in toward the door
        AudioSource buzz;
        LanternFlicker.Burst burst;   // the stutter playing now, or null
        float nextBurst;              // Time.time of the next stutter

        public static PorchScene Create(Camera camera)
        {
            var go = new GameObject("Main menu porch");
            go.transform.position = Origin;
            var scene = go.AddComponent<PorchScene>();
            scene.view = camera;
            scene.savedPosition = camera.transform.position;
            scene.savedRotation = camera.transform.rotation;
            scene.savedFov = camera.fieldOfView;
            camera.fieldOfView = 38f;
            scene.Build();
            scene.LateUpdate();
            return scene;
        }

        /// <summary>Eases the camera toward the door, 0 to 1, for the walk-in when the player enters.</summary>
        public float Push { set => push = Mathf.Clamp01(value); }

        void Build()
        {
            var t = transform;

            // The house front: siding boards, trim at the corners, and the porch ceiling above.
            Shapes.Box(t, "Wall", new Vector3(0f, -0.2f, -0.2f), new Vector3(9f, 3.6f, 0.4f), Siding);
            for (var y = 0.22f; y < 3.3f; y += 0.26f)
                Shapes.Box(t, "Board", new Vector3(0f, y, 0.01f), new Vector3(9f, 0.035f, 0.03f), SidingShadow);
            Shapes.Box(t, "Ceiling", new Vector3(0.5f, 3.2f, 1.2f), new Vector3(10f, 0.14f, 3.2f), Ceiling);
            Shapes.Box(t, "Beam", new Vector3(0.5f, 3.0f, 2.6f), new Vector3(10f, 0.22f, 0.22f), Trim);

            // The front door, with a lit pane and a brass knob.
            var door = new Vector3(2.55f, 0f, 0f);
            Shapes.Box(t, "Door frame", door + new Vector3(0f, 0f, 0.03f), new Vector3(1.12f, 2.28f, 0.06f), Trim);
            Shapes.Box(t, "Door", door + new Vector3(0f, 0f, 0.06f), new Vector3(0.92f, 2.15f, 0.06f), DoorRed);
            Shapes.Box(t, "Door panel", door + new Vector3(0f, 0.25f, 0.1f), new Vector3(0.62f, 0.7f, 0.03f), DoorRed * 0.85f);
            Glow(Shapes.Box(t, "Door pane", door + new Vector3(0f, 1.45f, 0.08f), new Vector3(0.5f, 0.4f, 0.04f), Glass), 0.6f);
            Shapes.Box(t, "Knob", door + new Vector3(-0.34f, 1.0f, 0.12f), new Vector3(0.07f, 0.07f, 0.07f), Brass);
            Shapes.Box(t, "Mat", door + new Vector3(0f, 0f, 0.65f), new Vector3(1.0f, 0.03f, 0.6f), Mat);

            // A front window with warm light behind it, and a bench beneath.
            var window = new Vector3(-1.0f, 0.95f, 0f);
            Shapes.Box(t, "Window frame", window + new Vector3(0f, 0f, 0.04f), new Vector3(1.5f, 1.35f, 0.08f), Trim);
            Glow(Shapes.Box(t, "Window", window + new Vector3(0f, 0.1f, 0.07f), new Vector3(1.26f, 1.15f, 0.06f), Glass), 0.75f);
            Shapes.Box(t, "Mullion", window + new Vector3(0f, 0.1f, 0.11f), new Vector3(0.06f, 1.15f, 0.04f), Trim);
            Shapes.Box(t, "Transom", window + new Vector3(0f, 0.65f, 0.11f), new Vector3(1.26f, 0.06f, 0.04f), Trim);
            Shapes.Box(t, "Sill", window + new Vector3(0f, -0.06f, 0.12f), new Vector3(1.6f, 0.08f, 0.16f), Trim);
            var bench = new Vector3(-1.0f, 0f, 0.4f);
            Shapes.Box(t, "Bench seat", bench + new Vector3(0f, 0.42f, 0f), new Vector3(1.5f, 0.07f, 0.42f), Bench);
            Shapes.Box(t, "Bench back", bench + new Vector3(0f, 0.5f, -0.2f), new Vector3(1.5f, 0.42f, 0.06f), Bench);
            foreach (var x in new[] { -0.68f, 0.68f })
                Shapes.Box(t, "Bench leg", bench + new Vector3(x, 0f, 0f), new Vector3(0.07f, 0.42f, 0.38f), Bench * 0.8f);

            // A potted plant between the door and the window.
            var pot = new Vector3(0.75f, 0f, 0.45f);
            Shapes.Box(t, "Pot", pot, new Vector3(0.38f, 0.42f, 0.38f), Pot);
            Shapes.Box(t, "Pot rim", pot + Vector3.up * 0.38f, new Vector3(0.44f, 0.08f, 0.44f), Pot * 0.9f);
            Ball(t, "Leaves", pot + new Vector3(0f, 0.7f, 0f), 0.55f, Leaves);
            Ball(t, "Leaves", pot + new Vector3(0.14f, 0.92f, 0.05f), 0.38f, Leaves * 1.1f);
            Ball(t, "Leaves", pot + new Vector3(-0.13f, 0.86f, -0.04f), 0.36f, Leaves * 0.92f);

            // The deck, its boards, the steps down and the yard.
            Shapes.Box(t, "Deck", new Vector3(0.5f, -0.24f, 1.4f), new Vector3(10f, 0.24f, 2.8f), Deck);
            for (var x = -4.4f; x < 5.5f; x += 0.3f)
                Shapes.Box(t, "Deck gap", new Vector3(x, -0.01f, 1.4f), new Vector3(0.02f, 0.02f, 2.8f), DeckGap);
            Shapes.Box(t, "Deck edge", new Vector3(0.5f, -0.3f, 2.82f), new Vector3(10f, 0.3f, 0.08f), Trim);
            Shapes.Box(t, "Step", new Vector3(2.55f, -0.42f, 3.05f), new Vector3(1.5f, 0.2f, 0.4f), Deck);
            Shapes.Box(t, "Step", new Vector3(2.55f, -0.62f, 3.45f), new Vector3(1.5f, 0.2f, 0.4f), Deck);
            Shapes.Box(t, "Yard", new Vector3(0f, -0.72f, 8f), new Vector3(40f, 0.1f, 24f), Grass);

            // Posts and a railing along the front, open at the steps. No post
            // at the steps: from the camera it would stand behind the menu.
            foreach (var x in new[] { -4.6f, 4.3f })
                Shapes.Box(t, "Post", new Vector3(x, 0f, 2.6f), new Vector3(0.18f, 3.0f, 0.18f), Trim);
            Shapes.Box(t, "Rail", new Vector3(-1.5f, 0.85f, 2.6f), new Vector3(6.2f, 0.07f, 0.1f), Trim);
            for (var x = -4.4f; x < 1.5f; x += 0.22f)
                Shapes.Box(t, "Baluster", new Vector3(x, 0f, 2.6f), new Vector3(0.05f, 0.85f, 0.05f), Trim);

            // A mailbox out by the path.
            Art.Spawn("Mailbox", t, new Vector3(4.6f, -0.67f, 4.6f), Quaternion.Euler(0f, 200f, 0f));

            // The porch lantern beside the door, the brightest thing in the scene.
            var lantern = Art.Spawn("PorchLantern", t, LanternAt, Quaternion.identity);
            if (lantern != null) lanternGlass = lantern.GetComponentsInChildren<Renderer>();
            else lanternGlass = new[] { Glow(Shapes.Box(t, "Lantern", LanternAt + new Vector3(0f, -0.15f, 0.15f), new Vector3(0.22f, 0.3f, 0.22f), Glass), LampGlow) };
            var light = new GameObject("Lantern light");
            light.transform.SetParent(t, false);
            light.transform.localPosition = LanternAt + new Vector3(0f, -0.2f, 0.55f);
            lamp = light.AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = LampWarm;
            lamp.range = 7.5f;
            lamp.intensity = LampBrightness;
            lamp.shadows = LightShadows.None;

            // Now and then the bulb stutters, with a faint buzz and ticks to match.
            buzz = light.AddComponent<AudioSource>();
            buzz.playOnAwake = false;
            buzz.spatialBlend = 0.5f;
            buzz.volume = 0.15f;
            if (FindAnyObjectByType<AudioListener>() == null) view.gameObject.AddComponent<AudioListener>();
            nextBurst = Time.time + Random.Range(2.5f, 4f);

            // A few moths circling the lantern, and fireflies out in the yard.
            moths = new Transform[3];
            mothSeeds = new Vector3[moths.Length];
            for (var i = 0; i < moths.Length; i++)
            {
                moths[i] = Shapes.Box(t, "Moth", Vector3.zero, new Vector3(0.035f, 0.012f, 0.03f), new Color(0.95f, 0.9f, 0.82f)).transform;
                mothSeeds[i] = new Vector3(Random.value * 100f, 0.28f + 0.1f * i, (i % 2 == 0 ? 1f : -1f) * (1.6f + 0.5f * i));
            }
            fireflyMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Firefly" };
            fireflies = new Renderer[9];
            for (var i = 0; i < fireflies.Length; i++)
            {
                var at = new Vector3(Random.Range(-4.5f, 5.5f), Random.Range(-0.3f, 0.8f), Random.Range(3.4f, 5.2f));
                var f = Ball(t, "Firefly", at, 0.035f, Color.white);
                f.sharedMaterial = fireflyMaterial;
                fireflies[i] = f;
            }
        }

        static Renderer Glow(GameObject pane, float intensity)
        {
            var r = pane.GetComponent<Renderer>();
            r.sharedMaterial = Art.WindowGlass();
            Shapes.SetColor(r, Glass);
            Art.SetGlow(r, intensity, WindowLight);
            return r;
        }

        static Renderer Ball(Transform parent, string name, Vector3 center, float size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = Vector3.one * size;
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            Shapes.SetColor(r, color);
            return r;
        }

        void Update()
        {
            var time = Time.time;

            // The lantern breathes a little, like a warm bulb on old wiring.
            var flicker = 1f + 0.05f * (Mathf.PerlinNoise(time * 2.3f, 0f) - 0.5f) + 0.02f * Mathf.Sin(time * 11f);
            if (burst == null && time >= nextBurst && push <= 0f)
            {
                burst = LanternFlicker.Burst.Make(time);
                if (buzz.clip != null) Destroy(buzz.clip);
                buzz.clip = burst.Sound();
                buzz.Play();
            }
            if (burst != null)
            {
                flicker *= burst.Brightness(time);
                if (burst.Over(time)) { burst = null; nextBurst = time + Random.Range(7f, 15f); }
            }
            lamp.intensity = LampBrightness * flicker;
            foreach (var r in lanternGlass) Art.SetGlow(r, LampGlow * flicker);

            // Moths loop around the lantern on wobbly orbits.
            var centre = LanternAt + new Vector3(0f, -0.1f, 0.3f);
            for (var i = 0; i < moths.Length; i++)
            {
                var s = mothSeeds[i];
                var a = time * s.z + s.x;
                var r = s.y + 0.08f * Mathf.Sin(time * 3.1f + s.x);
                var bob = 0.12f * Mathf.Sin(time * 2.2f + s.x * 1.7f);
                var p = centre + new Vector3(Mathf.Cos(a) * r, bob, Mathf.Sin(a) * r * 0.7f + 0.15f);
                moths[i].localPosition = p;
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
            // A slow, hand-held drift, so the scene feels alive without pulling the eye.
            var time = Time.time;
            var drift = new Vector3(Mathf.Sin(time * 0.13f) * 0.18f, Mathf.Sin(time * 0.21f) * 0.06f, 0f);
            var eased = Mathf.SmoothStep(0f, 1f, push);
            var at = Vector3.Lerp(CameraAt + drift, new Vector3(2.0f, 1.45f, 3.4f), eased);
            var look = Vector3.Lerp(LookAt, new Vector3(2.55f, 1.25f, 0f), eased);
            view.transform.SetPositionAndRotation(
                transform.TransformPoint(at),
                Quaternion.LookRotation(transform.TransformPoint(look) - transform.TransformPoint(at)));
        }

        void OnDestroy()
        {
            if (fireflyMaterial != null) Destroy(fireflyMaterial);
            if (buzz != null && buzz.clip != null) Destroy(buzz.clip);
            if (view == null) return;
            view.transform.SetPositionAndRotation(savedPosition, savedRotation);
            view.fieldOfView = savedFov;
        }
    }
}
