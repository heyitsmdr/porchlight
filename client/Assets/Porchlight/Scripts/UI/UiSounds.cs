using UnityEngine;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// UI sound effects: a small, soft "bloop" when the pointer moves onto
    /// something you can click, and a rounder, louder bloop when you click it.
    /// It listens once on the panel's root, so elements need nothing of their
    /// own. Anything counts that is an enabled Button or Toggle, or carries
    /// one of the clickable classes (list rows, rail buttons, the wallet pill,
    /// or <see cref="ClickableClass"/> for anything new). Both sounds are made
    /// in code, a sine whose pitch rises quickly like a water drop, and are
    /// pitched slightly differently each time so a row of buttons doesn't
    /// sound mechanical.
    /// </summary>
    public sealed class UiSounds : MonoBehaviour
    {
        /// <summary>Add this class to any custom element that should bloop.</summary>
        public const string ClickableClass = "pl-clickable";

        static readonly string[] ClickableClasses =
        {
            ClickableClass, "pl-row", "pl-rail__button", "pl-pill--button",
        };

        const int Rate = 44100;
        const float HoverVolume = 0.07f;
        const float ClickVolume = 0.16f;
        const float MinGap = 0.04f;   // seconds between hover bloops, so sweeping across a toolbar isn't a buzz

        AudioSource source;
        AudioClip hover;
        AudioClip click;
        float lastHover = -1f;

        public static UiSounds Attach(GameObject host, VisualElement root)
        {
            var sounds = host.AddComponent<UiSounds>();
            sounds.source = host.AddComponent<AudioSource>();
            sounds.source.playOnAwake = false;
            sounds.source.spatialBlend = 0f;
            // Hover: small and high. Click: lower start, wider rise, a bit longer.
            sounds.hover = Bloop("UI hover", 0.08f, 640f, 900f, 0.022f, 0.016f);
            sounds.click = Bloop("UI click", 0.16f, 380f, 820f, 0.035f, 0.035f);
            // Pointer-enter trickles down from the root to each element entered;
            // pointer-down is seen here before any element can stop it.
            root.RegisterCallback<PointerEnterEvent>(sounds.OnPointerEnter, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerDownEvent>(sounds.OnPointerDown, TrickleDown.TrickleDown);
            return sounds;
        }

        void OnPointerEnter(PointerEnterEvent e)
        {
            if (e.target is not VisualElement ve || !IsClickable(ve)) return;
            var now = Time.unscaledTime;
            if (now - lastHover < MinGap) return;
            lastHover = now;
            Play(hover, HoverVolume);
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0) return;
            for (var ve = e.target as VisualElement; ve != null; ve = ve.parent)
            {
                if (!IsClickable(ve)) continue;
                Play(click, ClickVolume);
                return;
            }
        }

        static bool IsClickable(VisualElement ve)
        {
            if (!ve.enabledInHierarchy) return false;
            if (ve is Button || ve is Toggle) return true;
            foreach (var c in ClickableClasses)
                if (ve.ClassListContains(c)) return true;
            return false;
        }

        void Play(AudioClip clip, float volume)
        {
            source.pitch = Random.Range(0.95f, 1.05f);
            source.PlayOneShot(clip, volume);
        }

        // A water-drop bloop: a sine that glides up from one pitch to another
        // over rise seconds (fast at first, then settling), with a quiet
        // octave on top for a little body. It eases in over 4 ms so it never
        // clicks, dies away with the given decay and is faded to silence at the end.
        static AudioClip Bloop(string name, float length, float fromHz, float toHz, float rise, float decay)
        {
            var samples = new float[Mathf.RoundToInt(length * Rate)];
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (float)i / Rate;
                var glide = 1f - Mathf.Exp(-t / (rise * 0.4f));
                phase += 2f * Mathf.PI * Mathf.Lerp(fromHz, toHz, glide) / Rate;
                var attack = Mathf.Sin(Mathf.Clamp01(t / 0.004f) * Mathf.PI * 0.5f);
                var tail = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (length - 0.02f)) / 0.02f));
                var envelope = attack * Mathf.Exp(-t / decay) * tail;
                var body = Mathf.Sin(phase) + Mathf.Sin(phase * 2f) * 0.12f;
                samples[i] = body * envelope * 0.85f;
            }
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnDestroy()
        {
            if (hover != null) Destroy(hover);
            if (click != null) Destroy(click);
        }
    }
}
