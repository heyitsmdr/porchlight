using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Makes a renderer placed in a scene glow, the same way the game lights
    /// windows and lamps it builds itself (<see cref="Art.SetGlow"/>): put it
    /// on a pane with an emissive material such as Window glass, and set how
    /// bright and what colour. It shows in the Editor too, so a scene looks
    /// right while it is being edited.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Renderer))]
    public sealed class Glow : MonoBehaviour
    {
        [Tooltip("0 is off, about 1 is lit in daylight, and higher values bloom at night.")]
        [Min(0f)] public float intensity = 0.75f;
        public Color tint = new Color(1f, 0.6f, 0.28f);

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        void Apply()
        {
            if (TryGetComponent<Renderer>(out var r)) Art.SetGlow(r, intensity, tint);
        }
    }
}
