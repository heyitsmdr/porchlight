using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Placeholder floating text that always faces the camera, until there is real UI.
    /// </summary>
    public sealed class Label : MonoBehaviour
    {
        static Font font;

        public static TextMesh Create(Transform parent, Vector3 localPosition, float size = 0.06f)
        {
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var text = go.AddComponent<TextMesh>();
            text.font = font;
            text.fontSize = 48;
            text.characterSize = size;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.color = Color.white;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            go.AddComponent<Label>();
            return text;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
