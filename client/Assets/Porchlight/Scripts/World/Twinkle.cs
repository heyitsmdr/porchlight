using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Makes a string of lights twinkle: every <see cref="Glow"/> under this
    /// object slowly brightens and dims on its own rhythm around the
    /// intensity set on it. Put it on the group that holds the bulbs. The
    /// bulbs stay steady in the Editor and twinkle in Play mode.
    /// </summary>
    public sealed class Twinkle : MonoBehaviour
    {
        [Tooltip("How far each bulb dims, as a fraction of its own intensity.")]
        [Range(0f, 1f)] public float depth = 0.35f;
        [Tooltip("Roughly how many slow pulses each bulb makes a second.")]
        [Min(0f)] public float speed = 0.6f;

        Glow[] bulbs;
        Renderer[] renderers;
        float[] phase;
        float[] rate;

        void OnEnable()
        {
            bulbs = GetComponentsInChildren<Glow>();
            renderers = new Renderer[bulbs.Length];
            phase = new float[bulbs.Length];
            rate = new float[bulbs.Length];
            for (var i = 0; i < bulbs.Length; i++)
            {
                renderers[i] = bulbs[i].GetComponent<Renderer>();
                phase[i] = Random.value * Mathf.PI * 2f;
                rate[i] = Random.Range(0.7f, 1.3f);
            }
        }

        void Update()
        {
            var t = Time.time * speed * Mathf.PI * 2f;
            for (var i = 0; i < bulbs.Length; i++)
            {
                var wave = 0.5f + 0.5f * Mathf.Sin(t * rate[i] + phase[i]);
                Art.SetGlow(renderers[i], bulbs[i].intensity * (1f - depth * wave), bulbs[i].tint);
            }
        }

        void OnDisable()
        {
            // Back to each bulb's steady glow.
            if (bulbs == null) return;
            for (var i = 0; i < bulbs.Length; i++)
                if (renderers[i] != null) Art.SetGlow(renderers[i], bulbs[i].intensity, bulbs[i].tint);
        }
    }
}
