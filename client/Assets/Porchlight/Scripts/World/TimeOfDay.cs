using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Porchlight.Client.World
{
    /// <summary>
    /// The look of the time of day: sun or moon, sky, ambient light, fog and
    /// post-processing. A style test for now: T steps through day, dusk and
    /// night, blending between them. Later the server's world clock drives it.
    ///
    /// Lights in the world read <see cref="Darkness"/> (0 in daylight, 1 at
    /// night) to decide how brightly to shine. All of this is cosmetic.
    ///
    /// <see cref="SetHour"/> places the look at a clock hour, blending
    /// through dawn, day, dusk and night; the console's time command uses it.
    /// </summary>
    public sealed class TimeOfDay : MonoBehaviour
    {
        public enum Phase { Day, Dusk, Night }

        /// <summary>0 in full daylight, 1 at night. Lights scale with it.</summary>
        public static float Darkness { get; private set; }

        const float BlendSeconds = 2.5f;

        struct Look
        {
            public Color Sun;
            public float SunIntensity;
            public Vector2 SunAngles;      // elevation, compass heading (degrees)
            public float ShadowStrength;
            public Color AmbientSky, AmbientEquator, AmbientGround;
            public Color Fog;              // also the sky colour
            public float FogDensity;
            public Color ColorFilter;
            public float PostExposure;
            public float Darkness;

            public static Look Lerp(Look a, Look b, float t) => new Look
            {
                Sun = Color.Lerp(a.Sun, b.Sun, t),
                SunIntensity = Mathf.Lerp(a.SunIntensity, b.SunIntensity, t),
                SunAngles = Vector2.Lerp(a.SunAngles, b.SunAngles, t),
                ShadowStrength = Mathf.Lerp(a.ShadowStrength, b.ShadowStrength, t),
                AmbientSky = Color.Lerp(a.AmbientSky, b.AmbientSky, t),
                AmbientEquator = Color.Lerp(a.AmbientEquator, b.AmbientEquator, t),
                AmbientGround = Color.Lerp(a.AmbientGround, b.AmbientGround, t),
                Fog = Color.Lerp(a.Fog, b.Fog, t),
                FogDensity = Mathf.Lerp(a.FogDensity, b.FogDensity, t),
                ColorFilter = Color.Lerp(a.ColorFilter, b.ColorFilter, t),
                PostExposure = Mathf.Lerp(a.PostExposure, b.PostExposure, t),
                Darkness = Mathf.Lerp(a.Darkness, b.Darkness, t),
            };
        }

        // Warm, soft daylight; a golden-mauve dusk; a deep blue night lit by lamps.
        // The sky is a plain colour matching the fog, so the horizon melts away.
        static readonly Look DayLook = new Look
        {
            Sun = new Color(1f, 0.93f, 0.82f), SunIntensity = 1.35f, SunAngles = new Vector2(48f, 150f), ShadowStrength = 0.75f,
            AmbientSky = new Color(0.58f, 0.64f, 0.72f), AmbientEquator = new Color(0.58f, 0.55f, 0.47f), AmbientGround = new Color(0.34f, 0.3f, 0.24f),
            Fog = new Color(0.7f, 0.8f, 0.88f), FogDensity = 0.0025f,
            ColorFilter = Color.white, PostExposure = 0f, Darkness = 0f,
        };

        static readonly Look DuskLook = new Look
        {
            Sun = new Color(1f, 0.68f, 0.45f), SunIntensity = 0.85f, SunAngles = new Vector2(14f, 250f), ShadowStrength = 0.65f,
            AmbientSky = new Color(0.4f, 0.37f, 0.5f), AmbientEquator = new Color(0.46f, 0.36f, 0.33f), AmbientGround = new Color(0.17f, 0.14f, 0.13f),
            Fog = new Color(0.56f, 0.45f, 0.5f), FogDensity = 0.005f,
            ColorFilter = new Color(1f, 0.95f, 0.9f), PostExposure = -0.05f, Darkness = 0.6f,
        };

        // Dawn is dusk's colours with the sun low in the east instead of the west.
        static readonly Look DawnLook = WithSun(DuskLook, new Vector2(12f, 95f));

        static Look WithSun(Look look, Vector2 angles) { look.SunAngles = angles; return look; }

        static readonly Look NightLook = new Look
        {
            Sun = new Color(0.58f, 0.68f, 1f), SunIntensity = 0.26f, SunAngles = new Vector2(42f, 120f), ShadowStrength = 0.5f,
            AmbientSky = new Color(0.11f, 0.13f, 0.23f), AmbientEquator = new Color(0.08f, 0.09f, 0.14f), AmbientGround = new Color(0.04f, 0.04f, 0.06f),
            Fog = new Color(0.06f, 0.07f, 0.13f), FogDensity = 0.008f,
            ColorFilter = new Color(0.92f, 0.94f, 1f), PostExposure = -0.1f, Darkness = 1f,
        };

        // Clock hours where each look is at full strength; between two keys
        // the look blends from one to the next.
        static readonly (float Hour, Look Look)[] Clock =
        {
            (0f, NightLook), (4.5f, NightLook), (6.5f, DawnLook), (9f, DayLook),
            (16f, DayLook), (18.5f, DuskLook), (20.5f, NightLook), (24f, NightLook),
        };

        Light sun;
        Camera view;
        ColorAdjustments grading;
        Phase phase = Phase.Day;
        Look from, current, target = DayLook;
        float? hour;
        float blend = 1f;
        GUIStyle hint;

        public Phase Current => phase;

        /// <summary>The clock hour last set with <see cref="SetHour"/>, or null when showing a phase.</summary>
        public float? Hour => hour;

        /// <summary>What the corner label shows: the phase, or the hour as HH:MM.</summary>
        public string Describe() => hour is float h ? $"{(int)h:00}:{(int)Mathf.Round(h % 1f * 60f) % 60:00}" : phase.ToString();

        public void Bind(Camera camera)
        {
            sun = RenderSettings.sun;
            if (sun == null)
                foreach (var l in FindObjectsByType<Light>())
                    if (l.type == LightType.Directional) { sun = l; break; }
            if (sun != null) sun.shadows = LightShadows.Soft;

            // A plain sky the colour of the fog. Unity's procedural sky lights
            // up whenever the main light is high, which a moon would be too.
            view = camera;
            view.clearFlags = CameraClearFlags.SolidColor;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;

            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            BuildPostProcessing();

            current = from = DayLook;
            Apply(current);
        }

        /// <summary>Blends to <paramref name="next"/> over a couple of seconds, or jumps straight there.</summary>
        public void Set(Phase next, bool instant = false)
        {
            phase = next;
            hour = null;
            BlendTo(Target(next), instant);
        }

        /// <summary>
        /// Shows the look for a clock hour (0 to 24, fractions allowed),
        /// blending there over a couple of seconds or jumping straight there.
        /// </summary>
        public void SetHour(float h, bool instant = false)
        {
            h = Mathf.Repeat(h, 24f);
            hour = h;
            phase = h >= 9f && h < 17f ? Phase.Day : h >= 6f && h < 20f ? Phase.Dusk : Phase.Night;
            BlendTo(AtHour(h), instant);
        }

        void BlendTo(Look look, bool instant)
        {
            target = look;
            from = current;
            blend = 0f;
            if (!instant) return;
            blend = 1f;
            current = target;
            Apply(current);
        }

        static Look AtHour(float h)
        {
            for (var i = 1; i < Clock.Length; i++)
            {
                if (h > Clock[i].Hour) continue;
                var (h0, a) = Clock[i - 1];
                var (h1, b) = Clock[i];
                return Look.Lerp(a, b, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(h0, h1, h)));
            }
            return NightLook;
        }

        void BuildPostProcessing()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.Neutral);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.9f);
            bloom.scatter.Override(0.7f);
            bloom.tint.Override(new Color(1f, 0.9f, 0.78f));
            grading = profile.Add<ColorAdjustments>(true);
            grading.contrast.Override(8f);
            grading.saturation.Override(12f);
            grading.colorFilter.Override(Color.white);
            grading.postExposure.Override(0f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.2f);
            vignette.smoothness.Override(0.5f);

            var volume = new GameObject("Post-processing").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.tKey.wasPressedThisFrame && !Hud.Typing)
                Set(phase == Phase.Day ? Phase.Dusk : phase == Phase.Dusk ? Phase.Night : Phase.Day);

            if (blend >= 1f) return;
            blend = Mathf.Min(1f, blend + Time.deltaTime / BlendSeconds);
            current = Look.Lerp(from, target, Mathf.SmoothStep(0f, 1f, blend));
            Apply(current);
        }

        static Look Target(Phase p) => p == Phase.Day ? DayLook : p == Phase.Dusk ? DuskLook : NightLook;

        void Apply(Look look)
        {
            Darkness = look.Darkness;
            if (sun != null)
            {
                sun.color = look.Sun;
                sun.intensity = look.SunIntensity;
                sun.shadowStrength = look.ShadowStrength;
                sun.transform.rotation = Quaternion.Euler(look.SunAngles.x, look.SunAngles.y, 0f);
            }
            RenderSettings.ambientSkyColor = look.AmbientSky;
            RenderSettings.ambientEquatorColor = look.AmbientEquator;
            RenderSettings.ambientGroundColor = look.AmbientGround;
            RenderSettings.fogColor = look.Fog;
            RenderSettings.fogDensity = look.FogDensity;
            if (view != null) view.backgroundColor = look.Fog;
            if (grading != null)
            {
                grading.colorFilter.value = look.ColorFilter;
                grading.postExposure.value = look.PostExposure;
            }
        }

        void OnGUI()
        {
            Hud.BeginGUI();
            hint ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.LowerRight, normal = { textColor = new Color(1f, 1f, 1f, 0.8f) } };
            GUI.Label(new UnityEngine.Rect(Hud.Width - 220, Hud.Height - 28, 210, 22), $"{Describe()} (T to change)", hint);
        }
    }
}
