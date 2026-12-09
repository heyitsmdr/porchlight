using UnityEngine;

namespace Porchlight.Client.Menu
{
    /// <summary>
    /// The front door's creak on the main menu, made in code like the
    /// lantern's buzz (<see cref="LanternFlicker"/>) until the game has
    /// recorded sound effects: a soft latch click, then a thin, wavering
    /// stick-slip creak from the hinge, the kind an old door makes when it
    /// is pushed open gently. Each one is a little different.
    /// </summary>
    static class DoorCreak
    {
        const int Rate = 44100;

        /// <summary>A creak about <paramref name="seconds"/> long, as a clip to play from its start. The caller destroys it.</summary>
        public static AudioClip Make(float seconds)
        {
            var samples = new float[Mathf.CeilToInt((seconds + 0.3f) * Rate)];
            var random = new System.Random();
            float Noise() => (float)(random.NextDouble() * 2.0 - 1.0);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            // The hinge sticks and slips: a train of small knocks. Their rate
            // is what we hear as the creak's pitch, wandering, rising a little
            // as the door gets going and sagging as it slows.
            var pulses = new float[samples.Length];
            var wobble = Range(0f, 10f);
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (float)i / Rate;
                var through = Mathf.Clamp01(t / seconds);
                if (through >= 1f) break;
                var rate = Mathf.Lerp(120f, 200f, Mathf.Sin(through * Mathf.PI))
                           * (1f + 0.12f * Mathf.Sin(t * 5.3f + wobble) + 0.06f * Mathf.Sin(t * 13.1f + wobble * 2f));
                phase += rate / Rate;
                if (phase < 1f) continue;
                phase -= 1f;
                // Swells in and out, so it creaks rather than hums.
                var loud = Mathf.Clamp01(t / 0.12f) * Mathf.Clamp01((seconds - t) / 0.35f)
                           * (0.55f + 0.45f * Mathf.PerlinNoise(t * 3.2f, wobble));
                pulses[i] = loud * Range(0.6f, 1f);
            }

            // Each knock rings the hinge and the door's wood: a few damped resonances.
            Resonate(pulses, samples, 620f, 120f, 1f);
            Resonate(pulses, samples, 1050f, 160f, 0.6f);
            Resonate(pulses, samples, 1700f, 240f, 0.3f);

            // A soft click as the latch lets go, just before the creak.
            var clickLength = Mathf.RoundToInt(0.03f * Rate);
            for (var i = 0; i < clickLength; i++)
                samples[i] += Noise() * 0.5f * Mathf.Exp(-i / (0.005f * Rate));

            // Take off the harsh top, then level it.
            var low = 0f;
            var lower = 0f;
            var peak = 0.0001f;
            for (var i = 0; i < samples.Length; i++)
            {
                low += 0.3f * (samples[i] - low);
                lower += 0.3f * (low - lower);
                samples[i] = lower;
                peak = Mathf.Max(peak, Mathf.Abs(lower));
            }
            var gain = 0.8f / peak;
            for (var i = 0; i < samples.Length; i++) samples[i] *= gain;

            var clip = AudioClip.Create("Door creak", samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // A two-pole resonator at frequency hz with bandwidth width, driven by input, added into output.
        static void Resonate(float[] input, float[] output, float hz, float width, float level)
        {
            var r = Mathf.Exp(-Mathf.PI * width / Rate);
            var a1 = 2f * r * Mathf.Cos(2f * Mathf.PI * hz / Rate);
            var a2 = -r * r;
            float y1 = 0f, y2 = 0f;
            for (var i = 0; i < input.Length; i++)
            {
                var y = input[i] + a1 * y1 + a2 * y2;
                y2 = y1;
                y1 = y;
                output[i] += y * level * (1f - r);
            }
        }
    }
}
