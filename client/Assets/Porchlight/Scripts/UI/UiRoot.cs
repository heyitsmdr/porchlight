using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>
    /// The game's UI Toolkit panel. Builds one full-screen document in code,
    /// with the theme and stylesheet from <c>UI/Resources/UI/</c>, and four
    /// layers from back to front: nameplates over the world, HUD pieces, windows, and overlays such as
    /// menus and tooltips. The panel follows <see cref="Hud.Scale"/>, so the
    /// console's <c>uiscale</c> command scales it too.
    ///
    /// The statics are reset in <see cref="Create"/> because the project
    /// enters Play Mode without a domain reload.
    /// </summary>
    public sealed class UiRoot : MonoBehaviour
    {
        const string ThemePath = "UI/PorchlightTheme";
        const string StylePath = "UI/Porchlight";

        static UIDocument document;
        static PanelSettings settings;

        public static VisualElement Root => document != null ? document.rootVisualElement : null;
        public static VisualElement HudLayer { get; private set; }
        public static VisualElement WindowLayer { get; private set; }
        public static VisualElement OverlayLayer { get; private set; }

        /// <summary>Makes the UI under <paramref name="parent"/>. Call before anything registers windows.</summary>
        public static UiRoot Create(Transform parent)
        {
            var go = new GameObject("UI");
            go.transform.SetParent(parent, false);
            go.SetActive(false); // set the panel up before UIDocument enables

            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.name = "Porchlight UI";
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ThemePath);
            if (settings.themeStyleSheet == null) Debug.LogWarning($"UI theme not found at Resources/{ThemePath}");
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = Hud.Scale;
            settings.clearColor = false;

            var ui = go.AddComponent<UiRoot>();
            document = go.AddComponent<UIDocument>();
            document.panelSettings = settings;
            go.SetActive(true);
            ui.Build();

            // UI Toolkit takes pointer and keyboard input through an
            // EventSystem; the project uses only the Input System, so it needs
            // the Input System's UI module.
            if (EventSystem.current == null)
            {
                var events = new GameObject("EventSystem");
                events.transform.SetParent(parent, false);
                events.AddComponent<EventSystem>();
                events.AddComponent<InputSystemUIInputModule>();
            }
            return ui;
        }

        void Build()
        {
            var root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.AddToClassList("pl-root");
            var sheet = Resources.Load<StyleSheet>(StylePath);
            if (sheet != null) root.styleSheets.Add(sheet);
            else Debug.LogWarning($"UI stylesheet not found at Resources/{StylePath}");

            Nameplates.Attach(gameObject, Layer(root, "nameplates"));
            HudLayer = Layer(root, "hud");
            WindowLayer = Layer(root, "windows");
            OverlayLayer = Layer(root, "overlay");
            WindowManager.Attach(WindowLayer);

            // Tab is a game key (it toggles the inventory), so outside a text
            // field it must not walk focus through the UI, or it would land
            // in a field and stop working. In a field it still moves to the next.
            root.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (TextFocused) return;
                if (e.direction != NavigationMoveEvent.Direction.Next && e.direction != NavigationMoveEvent.Direction.Previous) return;
                e.StopPropagation();
                root.focusController?.IgnoreEvent(e);
            }, TrickleDown.TrickleDown);
            UiSounds.Attach(gameObject, root);
        }

        static VisualElement Layer(VisualElement root, string name)
        {
            var layer = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            layer.AddToClassList("pl-layer");
            root.Add(layer);
            return layer;
        }

        void Update()
        {
            if (settings != null && !Mathf.Approximately(settings.scale, Hud.Scale)) settings.scale = Hud.Scale;

            // Escape leaves a text field, so the game's keys work again.
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && FocusedText() is { } field) field.Blur();

            WindowManager.Tick();
            PopupMenu.Tick();
        }

        void OnDestroy()
        {
            if (settings != null) Destroy(settings);
            document = null;
            settings = null;
            HudLayer = WindowLayer = OverlayLayer = null;
        }

        /// <summary>
        /// Whether a screen position (pixels, origin bottom-left, as the Input
        /// System reports it) is over a piece of UI, so the world should
        /// ignore clicks and scrolling there.
        /// </summary>
        public static bool IsPointerOver(Vector2 screen)
        {
            var panel = Root?.panel;
            if (panel == null) return false;
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            var picked = panel.Pick(p);
            return picked != null && picked != panel.visualTree && picked != Root;
        }

        /// <summary>True while a UI text field has keyboard focus.</summary>
        public static bool TextFocused => FocusedText() != null;

        static VisualElement FocusedText()
        {
            var focused = Root?.panel?.focusController?.focusedElement as VisualElement;
            return focused?.GetFirstOfType<TextField>() != null ? focused : null;
        }
    }
}
