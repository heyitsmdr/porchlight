using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Sound effects that happen at a place in the world: a soft, low "tup"
    /// when something is placed and a light rising "pip" when it is picked
    /// up. Both are made in code, like the UI bloops (see UiSounds), and kept
    /// quiet and rounded: gentle fades in and out, no clicks or noise. Sounds
    /// are at full volume anywhere the overhead camera usually looks and fade
    /// out with distance, so a neighbour down the street is quieter than you.
    /// </summary>
    public static class WorldSounds
    {
        const int Rate = 44100;
        const float PlacedVolume = 0.14f;
        const float PickedUpVolume = 0.11f;
        const float FullVolumeWithin = 20f; // metres from the camera
        const float SilentBeyond = 60f;

        static AudioClip placed;
        static AudioClip pickedUp;

        /// <summary>Plays the "placed" sound at a world position.</summary>
        public static void Placed(Vector3 position)
        {
            if (placed == null) placed = Tone("Placed", 0.32f, 240f, 175f, 0.012f, 0.07f);
            Play(placed, position, PlacedVolume, Random.Range(0.96f, 1.04f));
        }

        /// <summary>Plays the "picked up" sound at a world position.</summary>
        public static void PickedUp(Vector3 position)
        {
            if (pickedUp == null) pickedUp = Tone("Picked up", 0.28f, 330f, 440f, 0.015f, 0.06f);
            Play(pickedUp, position, PickedUpVolume, Random.Range(0.96f, 1.04f));
        }

        static void Play(AudioClip clip, Vector3 position, float volume, float pitch)
        {
            var go = new GameObject("Sound: " + clip.name);
            go.transform.position = position;
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = FullVolumeWithin;
            source.maxDistance = SilentBeyond;
            source.dopplerLevel = 0f;
            source.Play();
            Object.Destroy(go, clip.length / pitch + 0.1f);
        }

        // A soft, woody tone: a sine gliding from one pitch to another with a
        // quiet octave above it, eased in over attack seconds and dying away
        // with the given decay. The end is faded to silence so it never clicks.
        static AudioClip Tone(string name, float length, float fromHz, float toHz, float attack, float decay)
        {
            var samples = new float[Mathf.RoundToInt(length * Rate)];
            var phase = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = (float)i / Rate;
                var glide = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.06f));
                phase += 2f * Mathf.PI * Mathf.Lerp(fromHz, toHz, glide) / Rate;
                var rise = Mathf.Sin(Mathf.Clamp01(t / attack) * Mathf.PI * 0.5f);
                var tail = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (length - 0.05f)) / 0.05f));
                var envelope = rise * Mathf.Exp(-t / decay) * tail;
                var body = Mathf.Sin(phase) + Mathf.Sin(phase * 2f) * 0.18f * Mathf.Exp(-t / 0.03f);
                samples[i] = body * envelope * 0.8f;
            }
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
