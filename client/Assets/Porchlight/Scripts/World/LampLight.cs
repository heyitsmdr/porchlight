using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// A lamp model's glowing glass and its real light, following
    /// <see cref="TimeOfDay.Darkness"/>. A switched-on lamp glows faintly by
    /// day and brightly at night, and its light only matters after dark.
    /// Lamps that come on by themselves at dusk (street lamps) set
    /// <see cref="LightsUpFrom"/>. Cosmetic only.
    /// </summary>
    public sealed class LampLight : MonoBehaviour
    {
        static readonly Color Warm = new Color(1f, 0.74f, 0.44f);

        const float DayGlow = 0.6f;
        const float NightGlow = 2.2f;   // enough to bloom without washing out to white

        /// <summary>Switched on: a porch lantern while its owner is online, a street lamp always.</summary>
        public bool On = true;

        /// <summary>Darkness below which the lamp stays dark even when on, for lamps on a dusk sensor; 0 for none.</summary>
        public float LightsUpFrom;

        Renderer[] glass;
        Light lamp;
        float brightness;
        float level = -1f;

        /// <summary>Adds a lamp to <paramref name="model"/> with a point light at <paramref name="lightPosition"/>, in the model's space.</summary>
        public static LampLight Add(GameObject model, Vector3 lightPosition, float range, float brightness)
        {
            var l = model.AddComponent<LampLight>();
            l.glass = model.GetComponentsInChildren<Renderer>();
            l.brightness = brightness;
            var go = new GameObject("Light");
            go.transform.SetParent(model.transform, false);
            go.transform.localPosition = lightPosition;
            l.lamp = go.AddComponent<Light>();
            l.lamp.type = LightType.Point;
            l.lamp.color = Warm;
            l.lamp.range = range;
            l.lamp.shadows = LightShadows.None;
            l.Apply(0f);
            return l;
        }

        void Update()
        {
            var d = TimeOfDay.Darkness;
            var target = !On ? 0f : LightsUpFrom > 0f ? Mathf.InverseLerp(LightsUpFrom, LightsUpFrom + 0.3f, d) : 1f;
            if (Mathf.Approximately(target * (0.2f + d), level)) return;
            Apply(target);
        }

        void Apply(float on)
        {
            var d = TimeOfDay.Darkness;
            level = on * (0.2f + d);
            foreach (var r in glass) Art.SetGlow(r, on * Mathf.Lerp(DayGlow, NightGlow, d));
            lamp.intensity = on * brightness * d;
            lamp.enabled = lamp.intensity > 0.01f;
        }
    }
}
