using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// A banner at the top centre of the screen for a mode the player is in,
    /// such as placing garden boxes: a white HUD pill with a round coloured
    /// icon, a title, a count chip, and a line of key hints drawn as little
    /// key caps. It pops in and out like a window. It never takes the
    /// pointer, so clicks pass through to the world. One banner at a time.
    /// </summary>
    public static class ModeBanner
    {
        /// <summary>A key and what it does, shown as "[key] action".</summary>
        public readonly struct Hint
        {
            public readonly string Key;
            public readonly string Action;
            public Hint(string key, string action) { Key = key; Action = action; }
        }

        static VisualElement banner;
        static Label title;
        static Label count;
        static VisualElement hints;
        static string hintsShown;

        /// <summary>
        /// Shows the banner, or updates it if it is already up. Safe to call
        /// every frame: only what changed is touched.
        /// </summary>
        public static void Show(string icon, string themeClass, string heading, string countText, params Hint[] keys)
        {
            if (banner?.panel == null) Build(icon, themeClass);
            if (banner == null) return;
            if (title.text != heading) title.text = heading;
            if (count.text != countText) count.text = countText;
            count.style.display = string.IsNullOrEmpty(countText) ? DisplayStyle.None : DisplayStyle.Flex;

            var key = "";
            foreach (var k in keys) key += k.Key + "\u0001" + k.Action + "\u0002";
            if (key == hintsShown) return;
            hintsShown = key;
            hints.Clear();
            foreach (var k in keys)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("pl-banner__hint");
                row.Add(Text(k.Key, "pl-banner__key"));
                row.Add(Text(k.Action, "pl-banner__action"));
                hints.Add(row);
            }
        }

        public static void Hide()
        {
            if (banner == null) return;
            var leaving = banner;
            banner = null;
            hintsShown = null;
            leaving.AddToClassList("pl-banner--hidden");
            leaving.schedule.Execute(leaving.RemoveFromHierarchy).ExecuteLater(150);
        }

        static void Build(string icon, string themeClass)
        {
            var layer = UiRoot.HudLayer;
            if (layer == null) return;

            banner = Box("pl-banner");
            banner.AddToClassList("pl-banner--hidden");
            if (!string.IsNullOrEmpty(themeClass)) banner.AddToClassList(themeClass);

            var tile = Box("pl-banner__icon");
            tile.Add(new Icon(icon, 22f, 2.4f));
            banner.Add(tile);

            var body = Box("pl-banner__body");
            var top = Box("pl-hstack");
            title = Text("", "pl-banner__title");
            count = Text("", "pl-banner__count");
            top.Add(title);
            top.Add(count);
            body.Add(top);
            hints = Box("pl-banner__hints");
            body.Add(hints);
            banner.Add(body);

            layer.Add(banner);
            var showing = banner;
            showing.schedule.Execute(() => showing.RemoveFromClassList("pl-banner--hidden"));
        }

        static VisualElement Box(string cls)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls);
            return e;
        }

        static Label Text(string text, string cls)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            return l;
        }
    }
}
