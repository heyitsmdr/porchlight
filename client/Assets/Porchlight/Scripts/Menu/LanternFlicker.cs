using System.Collections.Generic;
using UnityEngine;

namespace Porchlight.Client.Menu
{
    /// <summary>
    /// The porch lantern's occasional stutter on the main menu: a few quick
    /// dips in brightness, and a sound built to match them, a faint mains
    /// buzz with a soft tick each time the filament cuts out and back in.
    /// The sound is made in code, so it lines up with the dips exactly.
    /// </summary>
    static class LanternFlicker
    {
        const int Rate = 44100;

        public sealed class Burst
        {
            readonly float start;
            readonly List<(float at, float length, float depth)> dips = new List<(float, float, float)>();
            float end;

            /// <summary>A new stutter beginning at <paramref name="time"/>: two to four dips over about half a second.</summary>
            public static Burst Make(float time)
            {
                var b = new Burst(time);
                var at = 0f;
                var count = Random.Range(2, 5);
                for (var i = 0; i < count; i++)
                {
                    var length = Random.value < 0.25f ? Random.Range(0.1f, 0.16f) : Random.Range(0.035f, 0.08f);
                    b.dips.Add((at, length, Random.Range(0.3f, 0.7f)));
                    at += length + Random.Range(0.05f, 0.16f);
                }
                b.end = at;
                return b;
            }

            Burst(float time) => start = time;

            /// <summary>The lamp's brightness multiplier at <paramref name="time"/>: 1 except during a dip.</summary>
            public float Brightness(float time)
            {
                var t = time - start;
                foreach (var d in dips)
                    if (t >= d.at && t < d.at + d.length) return d.depth;
                return 1f;
            }

            public bool Over(float time) => time - start >= end;

            /// <summary>The buzz and ticks for this stutter, as a clip to play from its start. The caller destroys it.</summary>
            public AudioClip Sound()
            {
                var length = end + 0.25f;
                var samples = new float[Mathf.CeilToInt(length * Rate)];
                var noise = new System.Random();
                float Noise() => (float)(noise.NextDouble() * 2.0 - 1.0);

                // A low 120 Hz buzz with a few harmonics, louder while the filament arcs.
                for (var i = 0; i < samples.Length; i++)
                {
                    var t = (float)i / Rate;
                    var fade = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((end + 0.08f - t) / 0.08f);
                    if (fade <= 0f) continue;
                    var arcing = Brightness(start + t) < 1f;
                    var hum = 0f;
                    for (var k = 1; k <= 6; k++) hum += Mathf.Sin(2f * Mathf.PI * 120f * k * t) / k;
                    samples[i] = fade * (hum * (arcing ? 0.13f : 0.045f) + Noise() * (arcing ? 0.03f : 0.008f));
                }

                // A soft tick as each dip starts and ends.
                foreach (var d in dips)
                {
                    Tick(samples, d.at, 0.5f, Noise);
                    Tick(samples, d.at + d.length, 0.3f, Noise);
                }

                // Take the edge off, then level it.
                var low = 0f;
                var peak = 0.0001f;
                for (var i = 0; i < samples.Length; i++)
                {
                    low += 0.35f * (samples[i] - low);
                    samples[i] = low;
                    peak = Mathf.Max(peak, Mathf.Abs(low));
                }
                var gain = 0.8f / peak;
                for (var i = 0; i < samples.Length; i++) samples[i] *= gain;

                var clip = AudioClip.Create("Lantern flicker", samples.Length, 1, Rate, false);
                clip.SetData(samples, 0);
                return clip;
            }

            static void Tick(float[] samples, float at, float loudness, System.Func<float> noise)
            {
                var from = Mathf.RoundToInt(at * Rate);
                var count = Mathf.RoundToInt(0.025f * Rate);
                for (var i = 0; i < count && from + i < samples.Length; i++)
                    samples[from + i] += noise() * loudness * Mathf.Exp(-i / (0.004f * Rate));
            }
        }
    }
}
