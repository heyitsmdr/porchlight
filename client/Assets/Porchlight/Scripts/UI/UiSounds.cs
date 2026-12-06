using UnityEngine;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// UI sound effects. For now just one: a very soft tick when the pointer
    /// moves onto an enabled button, anywhere in the UI. It listens once on
    /// the panel's root, so buttons need nothing of their own. The tick is
    /// made in code, a short wooden "tock" with a little pitch drop, and is
    /// pitched slightly differently each time so a row of buttons doesn't
    /// sound mechanical.
    /// </summary>
    public sealed class UiSounds : MonoBehaviour
    {
        const int Rate = 44100;
        const float HoverVolume = 0.05f;
        const float MinGap = 0.04f;   // seconds between ticks, so sweeping across a toolbar isn't a buzz

        AudioSource source;
        AudioClip hover;
        float lastHover = -1f;

        public static UiSounds Attach(GameObject host, VisualElement root)
        {
            var sounds = host.AddComponent<UiSounds>();
            sounds.source = host.AddComponent<AudioSource>();
            sounds.source.playOnAwake = false;
            sounds.source.spatialBlend = 0f;
            sounds.hover = MakeHoverTick();
            // Pointer-enter trickles down from the root to each element entered.
            root.RegisterCallback<PointerEnterEvent>(sounds.OnPointerEnter, TrickleDown.TrickleDown);
            return sounds;
        }

        void OnPointerEnter(PointerEnterEvent e)
        {
            if (e.target is not Button button || !button.enabledInHierarchy) return;
            var now = Time.unscaledTime;
            if (now - lastHover < MinGap) return;
            lastHover = now;
            source.pitch = Random.Range(0.94f, 1.06f);
            source.PlayOneShot(hover, HoverVolume);
        }

        static AudioClip MakeHoverTick()
        {
            var samples = new float[Mathf.RoundToInt(0.05f * Rate)];
            var noise = new System.Random(7);
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (float)i / Rate;
                var freq = Mathf.Lerp(1500f, 1050f, Mathf.Clamp01(t / 0.02f));
                phase += 2f * Mathf.PI * freq / Rate;
                var attack = Mathf.Clamp01(t / 0.0015f);
                var body = Mathf.Sin(phase) * Mathf.Exp(-t / 0.008f);
                var click = (float)(noise.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / 0.0012f) * 0.25f;
                samples[i] = attack * (body + click) * 0.8f;
            }
            var clip = AudioClip.Create("UI hover", samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnDestroy()
        {
            if (hover != null) Destroy(hover);
        }
    }
}
