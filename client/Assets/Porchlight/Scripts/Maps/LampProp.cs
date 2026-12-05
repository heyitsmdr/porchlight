using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// Lights a lamp model placed in a map scene (a street lamp): its glass
    /// glows and its light comes on from dusk to dawn, like the lamps the
    /// client builds itself. Put it on the model's root.
    /// </summary>
    public sealed class LampProp : MonoBehaviour
    {
        [Tooltip("Where the light sits, from the model's origin. Street lamps: 2.9 m up (LIGHT_HEIGHT in art/blender/models/street_lamp.py).")]
        public Vector3 lightPosition = new Vector3(0f, 2.9f, 0f);
        public float range = 11f;
        public float brightness = 3.5f;
        [Tooltip("How dark it must be (0 = day, 1 = night) before the lamp comes on.")]
        [Range(0f, 1f)] public float lightsUpFrom = 0.3f;

        void Awake()
        {
            Art.UsePalette(gameObject);
            LampLight.Add(gameObject, lightPosition, range, brightness).LightsUpFrom = lightsUpFrom;
        }
    }
}
