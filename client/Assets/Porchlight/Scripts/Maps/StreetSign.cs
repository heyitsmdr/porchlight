using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// The text on a street sign: one face of a blade on a corner signpost.
    /// Names belong to each neighborhood, not the map, so the text set in
    /// the scene is only a placeholder: the client writes the neighborhood's
    /// name for the street when the map loads, shrinking it to fit the
    /// blade if it is long.
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public sealed class StreetSign : MonoBehaviour
    {
        [Tooltip("The street's ID, from the NeighborhoodMap's street list.")]
        public int street = 1;

        [Tooltip("The widest the name may be, in metres: the blade's length less a margin. 0 for no limit.")]
        public float maxWidth;

        float baseSize;

        public void SetName(string name)
        {
            var text = GetComponent<TextMesh>();
            // Painted on the board and hidden behind it. The scene's font
            // material shows through from the far side; this one doesn't.
            text.font = Art.SignFont;
            GetComponent<MeshRenderer>().sharedMaterial = Art.SignPaint();
            if (baseSize <= 0f) baseSize = text.characterSize;
            text.characterSize = baseSize;
            text.text = name;
            if (maxWidth <= 0f || text.font == null) return;

            // A TextMesh is characterSize / 10 metres for each pixel of the font.
            text.font.RequestCharactersInTexture(name, text.fontSize, text.fontStyle);
            var pixels = 0;
            foreach (var c in name)
                if (text.font.GetCharacterInfo(c, out var info, text.fontSize, text.fontStyle))
                    pixels += info.advance;
            var width = pixels * baseSize * 0.1f * transform.lossyScale.x;
            if (width > maxWidth) text.characterSize = baseSize * maxWidth / width;
        }
    }
}
