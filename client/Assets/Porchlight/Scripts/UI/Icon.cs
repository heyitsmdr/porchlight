using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// A line icon drawn with the vector painter, in the element's text
    /// colour, so hover and active states colour it through USS. Icons are
    /// outlines on a 24-unit grid, written as a small subset of SVG path
    /// data: M, L, H, V and Z (lowercase for relative), plus "O cx cy r" for
    /// a circle. Add an icon to <see cref="Paths"/> to use it by name.
    /// </summary>
    public sealed class Icon : VisualElement
    {
        public static readonly Dictionary<string, string> Paths = new Dictionary<string, string>
        {
            ["porchlight"] = "M9 3h6l1.5 4h-9z M8 7h8v8H8z M12 15v6 M9 21h6 O12 11 1.6",
            ["box"] = "M3 7L12 3L21 7V17L12 21L3 17Z M3 7L12 11L21 7 M12 11V21",
            ["info"] = "O12 12 9 M12 11v6 M12 7v1.5",
            ["mail"] = "M3 6h18v12H3z M3 6l9 7 9-7",
            ["coin"] = "O12 12 9 M12 6.5v11 M15 9.5H11L9.5 11L11 12.5H13L14.5 14L13 15.5H9",
            ["shop"] = "M4 9l1.5-5h13L20 9 M4 9v11h16V9 M4 9h16 M9 20v-6h6v6",
            ["home"] = "M4 11L12 4L20 11V20H4Z M10 20v-5h4v5",
            ["town"] = "M3 9L12 4L21 9Z M5.5 9v9 M10 9v9 M14 9v9 M18.5 9v9 M3 20h18",
            ["clock"] = "O12 12 9 M12 7v5l3.5 2",
            ["settings"] = "M4 6h9 M17 6h3 M4 12h3 M11 12h9 M4 18h11 M19 18h1 M15 4v4 M9 10v4 M17 16v4",
        };

        static readonly Regex Token = new Regex(@"[MmLlHhVvZzOo]|-?\d*\.?\d+", RegexOptions.Compiled);

        readonly string path;
        readonly float stroke;

        public Icon(string name, float size = 20f, float strokeWidth = 1.6f)
        {
            path = Paths.TryGetValue(name, out var p) ? p : "";
            stroke = strokeWidth;
            pickingMode = PickingMode.Ignore;
            AddToClassList("pl-icon");
            style.width = size;
            style.height = size;
            style.flexShrink = 0;
            generateVisualContent += Draw;
            // Hover and selection change the colour; repaint to follow it.
            RegisterCallback<CustomStyleResolvedEvent>(_ => MarkDirtyRepaint());
        }

        void Draw(MeshGenerationContext ctx)
        {
            var size = contentRect.size;
            if (size.x <= 0f || string.IsNullOrEmpty(path)) return;
            var k = Mathf.Min(size.x, size.y) / 24f;
            var p = ctx.painter2D;
            p.strokeColor = resolvedStyle.color;
            p.lineWidth = stroke * k;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            var tokens = new List<string>();
            foreach (Match m in Token.Matches(path)) tokens.Add(m.Value);

            var pos = Vector2.zero;
            var start = Vector2.zero;
            var open = false;
            var cmd = 'M';
            var i = 0;
            float Num() => float.Parse(tokens[i++], CultureInfo.InvariantCulture);
            Vector2 Pt(Vector2 v) => v * k;

            void Finish()
            {
                if (open) p.Stroke();
                open = false;
            }

            while (i < tokens.Count)
            {
                if (char.IsLetter(tokens[i][0])) cmd = tokens[i++][0];
                var rel = char.IsLower(cmd);
                switch (char.ToUpperInvariant(cmd))
                {
                    case 'M':
                        Finish();
                        var m = new Vector2(Num(), Num());
                        pos = rel ? pos + m : m;
                        start = pos;
                        p.BeginPath();
                        p.MoveTo(Pt(pos));
                        open = true;
                        cmd = rel ? 'l' : 'L'; // more pairs after M are lines
                        break;
                    case 'L':
                        var l = new Vector2(Num(), Num());
                        pos = rel ? pos + l : l;
                        p.LineTo(Pt(pos));
                        break;
                    case 'H':
                        var h = Num();
                        pos.x = rel ? pos.x + h : h;
                        p.LineTo(Pt(pos));
                        break;
                    case 'V':
                        var v = Num();
                        pos.y = rel ? pos.y + v : v;
                        p.LineTo(Pt(pos));
                        break;
                    case 'Z':
                        p.ClosePath();
                        pos = start;
                        Finish();
                        cmd = 'M';
                        break;
                    case 'O':
                        Finish();
                        var c = new Vector2(Num(), Num());
                        var r = Num();
                        p.BeginPath();
                        p.Arc(Pt(c), r * k, 0f, 360f);
                        p.ClosePath();
                        p.Stroke();
                        break;
                    default:
                        i++; // unknown token: skip it
                        break;
                }
            }
            Finish();
        }
    }
}
