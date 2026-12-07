using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Short "pops" for things placed in or taken out of the world. Popping
    /// in, a thing springs up from a squashed, smaller size, overshoots a
    /// little and settles at its own scale. Popping out, it swells a touch,
    /// then shrinks away and is destroyed. Either way the component removes
    /// itself (or its object) when done.
    /// </summary>
    public sealed class PopIn : MonoBehaviour
    {
        const float InDuration = 0.3f;
        const float OutDuration = 0.2f;

        Vector3 target;
        float elapsed;
        bool leaving;

        /// <summary>Pops <paramref name="t"/> in, ending at its current local scale.</summary>
        public static void Play(Transform t)
        {
            var pop = Get(t);
            pop.leaving = false;
            pop.elapsed = 0f;
            pop.Step();
        }

        /// <summary>
        /// Pops <paramref name="t"/> out and then destroys its object. Its
        /// colliders are switched off at once, so the pointer passes through.
        /// </summary>
        public static void Out(Transform t)
        {
            foreach (var c in t.GetComponentsInChildren<Collider>()) c.enabled = false;
            var pop = Get(t);
            pop.leaving = true;
            pop.elapsed = 0f;
            pop.Step();
        }

        static PopIn Get(Transform t)
        {
            var pop = t.GetComponent<PopIn>();
            if (pop != null) return pop;
            pop = t.gameObject.AddComponent<PopIn>();
            pop.target = t.localScale;
            return pop;
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            Step();
        }

        void Step()
        {
            if (leaving) StepOut();
            else StepIn();
        }

        void StepIn()
        {
            var p = Mathf.Clamp01(elapsed / InDuration);
            if (p >= 1f)
            {
                transform.localScale = target;
                Destroy(this);
                return;
            }
            // Height springs harder than width, so it reads as a little bounce.
            var wide = Mathf.LerpUnclamped(0.75f, 1f, BackOut(p, 1.6f));
            var tall = Mathf.LerpUnclamped(0.35f, 1f, BackOut(p, 2.2f));
            transform.localScale = Vector3.Scale(target, new Vector3(wide, tall, wide));
        }

        void StepOut()
        {
            var p = Mathf.Clamp01(elapsed / OutDuration);
            if (p >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            // A small swell over the first quarter, then an eased shrink to nothing.
            var swell = Mathf.Sin(Mathf.Clamp01(p / 0.25f) * Mathf.PI * 0.5f) * 0.06f;
            var shrink = p < 0.25f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (p - 0.25f) / 0.75f);
            var wide = (1f + swell) * Mathf.Lerp(0.5f, 1f, shrink);
            var tall = (1f + swell) * shrink;
            transform.localScale = Vector3.Scale(target, new Vector3(wide, tall, wide));
        }

        static float BackOut(float p, float overshoot)
        {
            var q = p - 1f;
            return 1f + q * q * ((overshoot + 1f) * q + overshoot);
        }

        void OnDestroy()
        {
            if (!leaving) transform.localScale = target;
        }
    }
}
