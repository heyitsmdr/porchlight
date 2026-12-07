using System.Collections.Generic;
using Porchlight.Client.Animation;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Shows a player character: the <c>Character</c> model built by
    /// art/blender/models/character.py, with one part shown per slot.
    /// The model holds every part as its own child, named
    /// <c>&lt;Slot&gt;_&lt;Style&gt;</c> (<c>Hair_Bob</c>, <c>Top_Tee</c>),
    /// all sharing an origin at the feet; <c>Body</c> is always shown.
    /// Everyone wears <see cref="DefaultLook"/> until players have an
    /// appearance on the server. Falls back to a capsule if the model
    /// isn't built. The model is skinned to a rig, and
    /// <see cref="Animator"/> plays its clips.
    /// </summary>
    public sealed class CharacterView : MonoBehaviour
    {
        /// <summary>The default look, the same as DEFAULT in character.py.</summary>
        public static readonly string[] DefaultLook =
            { "Face_Dot", "Brows_Soft", "Hair_Short", "Top_Tee", "Bottom_Pants", "Shoes_Sneakers" };

        static readonly Color FallbackColor = new Color(0.95f, 0.8f, 0.45f);

        readonly Dictionary<string, GameObject> parts = new Dictionary<string, GameObject>();
        static readonly List<CharacterView> active = new List<CharacterView>();

        /// <summary>
        /// Whether any character on the street (the player or a neighbour)
        /// stands within <paramref name="radius"/> metres of
        /// <paramref name="point"/>, measured across the ground.
        /// </summary>
        public static bool AnyNear(Vector3 point, float radius)
        {
            foreach (var c in active)
            {
                var d = c.transform.position - point;
                d.y = 0f;
                if (d.sqrMagnitude <= radius * radius) return true;
            }
            return false;
        }

        void OnEnable() => active.Add(this);
        void OnDisable() => active.Remove(this);

        /// <summary>Walks, stands and plays actions; null on the capsule fallback.</summary>
        public CharacterAnimator Animator { get; private set; }

        /// <summary>Plays an action if this character can animate; see <see cref="CharacterAnimator.Play"/>.</summary>
        public bool Play(CharacterAction action) => Animator != null && Animator.Play(action);

        /// <summary>
        /// Adds a character under <paramref name="parent"/>, standing on its
        /// origin and facing its forward.
        /// </summary>
        public static CharacterView Create(Transform parent, IReadOnlyCollection<string> look = null)
        {
            var model = Art.Spawn("Character", parent, Vector3.zero, Quaternion.identity);
            if (model == null) model = Fallback(parent);
            var view = model.AddComponent<CharacterView>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                if (t != model.transform) view.parts[t.name] = t.gameObject;
            view.Wear(look ?? DefaultLook);
            view.Animator = CharacterAnimator.Attach(model);
            return view;
        }

        /// <summary>
        /// Shows the named parts and the body, and hides every other part.
        /// Names that aren't in the model are ignored.
        /// </summary>
        public void Wear(IReadOnlyCollection<string> look)
        {
            var wanted = new HashSet<string>(look);
            foreach (var (name, part) in parts)
            {
                if (!name.Contains("_") && name != "Body") continue; // not a part (the fallback's pieces)
                part.SetActive(name == "Body" || wanted.Contains(name));
            }
        }

        static GameObject Fallback(Transform parent)
        {
            var root = new GameObject("Character");
            root.transform.SetParent(parent, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Capsule";
            Object.Destroy(body.GetComponent<Collider>()); // don't block clicks on tiles
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.up * 0.9f;
            body.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            Shapes.SetColor(body.GetComponent<Renderer>(), FallbackColor);
            Shapes.Box(root.transform, "Nose", new Vector3(0f, 1.3f, 0.3f), new Vector3(0.15f, 0.15f, 0.2f), FallbackColor * 0.7f);
            return root;
        }
    }
}
