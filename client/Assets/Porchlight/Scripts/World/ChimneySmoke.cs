using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Soft puffs of smoke rising from a chimney, drifting with a light
    /// breeze and growing before they thin away. Each puff is a low-poly
    /// ball that swells and then shrinks to nothing, which reads as smoke
    /// from the overhead camera without a particle shader. Turning it off
    /// lets the puffs already in the air finish.
    /// </summary>
    public sealed class ChimneySmoke : MonoBehaviour
    {
        const float Every = 0.55f;        // seconds between puffs
        const float Life = 3.6f;          // seconds a puff lasts
        const float Rise = 0.55f;         // metres a second
        const float StartSize = 0.18f;
        const float PeakSize = 0.62f;
        static readonly Vector3 Breeze = new Vector3(0.22f, 0f, 0.12f); // metres a second, in world space
        static readonly Color Puff = new Color(0.86f, 0.86f, 0.88f);

        sealed class Wisp
        {
            public Transform Transform;
            public float Age;
            public float Spin;
            public Vector3 Wobble;
        }

        readonly List<Wisp> wisps = new List<Wisp>();
        readonly Stack<Transform> spare = new Stack<Transform>();
        float nextPuff;

        /// <summary>Whether new puffs keep coming.</summary>
        public bool On { get; set; }

        /// <summary>Adds smoke at <paramref name="chimney"/>, the top of the flue.</summary>
        public static ChimneySmoke Add(Transform chimney)
        {
            var go = new GameObject("Chimney smoke");
            go.transform.SetParent(chimney, false);
            return go.AddComponent<ChimneySmoke>();
        }

        void Update()
        {
            var dt = Time.deltaTime;
            if (On && Time.time >= nextPuff)
            {
                nextPuff = Time.time + Every * Random.Range(0.8f, 1.2f);
                Emit();
            }

            for (var i = wisps.Count - 1; i >= 0; i--)
            {
                var w = wisps[i];
                w.Age += dt;
                var t = w.Age / Life;
                if (t >= 1f)
                {
                    w.Transform.gameObject.SetActive(false);
                    spare.Push(w.Transform);
                    wisps.RemoveAt(i);
                    continue;
                }
                // Rises, slowing a little as it goes, and drifts more the higher it gets.
                var tr = w.Transform;
                tr.position += (Vector3.up * Rise * (1f - 0.4f * t) + Breeze * (0.4f + t) + w.Wobble * Mathf.Sin(w.Age * 2.3f)) * dt;
                tr.Rotate(Vector3.up, w.Spin * dt, Space.World);
                // Swells quickly, then thins away to nothing.
                var size = t < 0.3f
                    ? Mathf.Lerp(StartSize, PeakSize, Mathf.SmoothStep(0f, 1f, t / 0.3f))
                    : Mathf.Lerp(PeakSize, 0f, Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.7f));
                tr.localScale = new Vector3(size, size * 0.85f, size);
            }
        }

        void Emit()
        {
            var tr = spare.Count > 0 ? spare.Pop() : NewPuff();
            tr.gameObject.SetActive(true);
            tr.position = transform.position + new Vector3(Random.Range(-0.06f, 0.06f), 0f, Random.Range(-0.06f, 0.06f));
            tr.rotation = Random.rotation;
            tr.localScale = Vector3.one * StartSize;
            wisps.Add(new Wisp
            {
                Transform = tr,
                Spin = Random.Range(-40f, 40f),
                Wobble = new Vector3(Random.Range(-0.08f, 0.08f), 0f, Random.Range(-0.08f, 0.08f)),
            });
        }

        Transform NewPuff()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Puff";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, true);
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            Shapes.SetColor(r, Puff);
            return go.transform;
        }
    }
}
