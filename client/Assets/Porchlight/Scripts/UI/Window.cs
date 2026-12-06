using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Porchlight.Client.UI
{
    /// <summary>What a feature declares about its window.</summary>
    public sealed class WindowSpec
    {
        public string Id;                      // stable, used to save the window's position
        public string Title;
        public string Icon;                    // a name from Icon.Paths, shown in the header; null for none
        public string Theme;                   // the system colour, a pl-sys--<theme> class in Porchlight.uss; defaults to Id
        public Key Hotkey = Key.None;          // toggles the window; Key.None for none
        public Vector2 Position = new Vector2(120, 120);
        public Vector2 Size = new Vector2(480, 360);

        /// <summary>The USS class that gives this window and its rail button their system colour.</summary>
        public string ThemeClass => "pl-sys--" + (string.IsNullOrEmpty(Theme) ? Id : Theme);
    }

    /// <summary>
    /// The shell every window shares: a header in the window's system colour
    /// with an icon, title, context text, header buttons, collapse and close,
    /// and a content area the feature fills. Drag the header to move it;
    /// clicking anywhere in it brings it to the front. Opening, closing and
    /// focus go through <see cref="WindowManager"/>.
    /// </summary>
    public sealed class Window : VisualElement
    {
        readonly Label context;
        readonly VisualElement header;
        const string HiddenClass = "pl-window--hidden";
        const long CloseMs = 130; // matches the closing transition in Porchlight.uss

        IVisualElementScheduledItem hideLater;
        bool dragging;
        int dragPointer;
        Vector2 dragStart, posStart;

        public WindowSpec Spec { get; }
        public VisualElement Content { get; }
        public VisualElement HeaderActions { get; }
        public bool IsOpen { get; private set; }
        public bool Collapsed { get; private set; }

        public event Action Opened;
        public event Action Closed;

        public Window(WindowSpec spec)
        {
            Spec = spec;
            name = "window-" + spec.Id;
            AddToClassList("pl-window");
            AddToClassList(spec.ThemeClass);
            style.left = spec.Position.x;
            style.top = spec.Position.y;
            style.width = spec.Size.x;
            style.height = spec.Size.y;
            style.display = DisplayStyle.None;
            AddToClassList(HiddenClass);

            header = new VisualElement();
            header.AddToClassList("pl-window__header");
            if (!string.IsNullOrEmpty(spec.Icon))
            {
                var tile = new VisualElement { pickingMode = PickingMode.Ignore };
                tile.AddToClassList("pl-window__icon");
                tile.Add(new Icon(spec.Icon, 20f, 2.2f));
                header.Add(tile);
            }
            var title = new Label(spec.Title) { pickingMode = PickingMode.Ignore };
            title.AddToClassList("pl-window__title");
            context = new Label { pickingMode = PickingMode.Ignore };
            context.AddToClassList("pl-window__context");
            var spacer = new VisualElement { pickingMode = PickingMode.Ignore };
            spacer.AddToClassList("pl-grow");
            HeaderActions = new VisualElement();
            HeaderActions.AddToClassList("pl-window__actions");
            header.Add(title);
            header.Add(context);
            header.Add(spacer);
            header.Add(HeaderActions);
            header.Add(IconButton("–", "Collapse", ToggleCollapsed));
            header.Add(IconButton("×", "Close", () => WindowManager.Close(this)));

            Content = new VisualElement();
            Content.AddToClassList("pl-window__content");
            // The drop shadow is drawn by this empty box behind everything,
            // not by the window itself: a filter renders its element through
            // an offscreen texture, which would soften the window's text.
            var shadow = new VisualElement { pickingMode = PickingMode.Ignore };
            shadow.AddToClassList("pl-window__shadow");
            Add(shadow);
            Add(header);
            Add(Content);

            RegisterCallback<PointerDownEvent>(_ => WindowManager.Focus(this), TrickleDown.TrickleDown);
            header.RegisterCallback<PointerDownEvent>(OnHeaderDown);
            header.RegisterCallback<PointerMoveEvent>(OnHeaderMove);
            header.RegisterCallback<PointerUpEvent>(OnHeaderUp);
            header.RegisterCallback<PointerCaptureOutEvent>(_ => dragging = false);
            RegisterCallback<GeometryChangedEvent>(_ => KeepOnScreen());
        }

        /// <summary>Short text after the title, such as "2 unread".</summary>
        public string Context
        {
            get => context.text;
            set => context.text = value ?? "";
        }

        /// <summary>Adds a small text button to the header, left of collapse and close.</summary>
        public Button AddHeaderButton(string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("pl-btn");
            b.AddToClassList("pl-btn--small");
            HeaderActions.Add(b);
            return b;
        }

        static Button IconButton(string glyph, string tooltip, Action click)
        {
            var b = new Button(click) { text = glyph, tooltip = tooltip };
            b.AddToClassList("pl-icon-btn");
            return b;
        }

        public void ToggleCollapsed()
        {
            Collapsed = !Collapsed;
            EnableInClassList("pl-window--collapsed", Collapsed);
            style.height = Collapsed ? new StyleLength(StyleKeyword.Auto) : new StyleLength(Spec.Size.y);
        }

        /// <summary>
        /// Shows or hides the window with a short animation: it pops in with
        /// a little overshoot and drops away when closed. The transitions are
        /// in Porchlight.uss (.pl-window and .pl-window--hidden); this only
        /// switches the class and the display at the right moments.
        /// </summary>
        internal void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            hideLater?.Pause();
            if (open)
            {
                if (resolvedStyle.display == DisplayStyle.None)
                {
                    // Lay it out in the hidden pose first, so there is a pose to animate from.
                    AddToClassList(HiddenClass);
                    style.display = DisplayStyle.Flex;
                    RegisterCallback<GeometryChangedEvent>(RevealOnce);
                }
                else
                {
                    RemoveFromClassList(HiddenClass); // reopened while still closing
                }
                Opened?.Invoke();
            }
            else
            {
                UnregisterCallback<GeometryChangedEvent>(RevealOnce);
                AddToClassList(HiddenClass);
                hideLater = schedule.Execute(() => style.display = DisplayStyle.None).StartingIn(CloseMs);
                Closed?.Invoke();
            }
        }

        void RevealOnce(GeometryChangedEvent evt)
        {
            UnregisterCallback<GeometryChangedEvent>(RevealOnce);
            if (IsOpen) RemoveFromClassList(HiddenClass);
        }

        internal void SetFocused(bool focused) => EnableInClassList("pl-window--focused", focused);

        internal void MoveTo(Vector2 position)
        {
            style.left = position.x;
            style.top = position.y;
            KeepOnScreen();
        }

        public Vector2 Position => new Vector2(resolvedStyle.left, resolvedStyle.top);

        // ---- Dragging ----

        void OnHeaderDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || (evt.target as VisualElement)?.GetFirstOfType<Button>() != null) return;
            dragging = true;
            dragPointer = evt.pointerId;
            dragStart = evt.position;
            posStart = Position;
            header.CapturePointer(dragPointer);
            evt.StopPropagation();
        }

        void OnHeaderMove(PointerMoveEvent evt)
        {
            if (!dragging || !header.HasPointerCapture(dragPointer)) return;
            var delta = (Vector2)evt.position - dragStart;
            var x = posStart.x + delta.x;
            var y = posStart.y + delta.y;
            style.left = x;
            style.top = y;
            KeepOnScreen();
        }

        void OnHeaderUp(PointerUpEvent evt)
        {
            if (!dragging) return;
            dragging = false;
            header.ReleasePointer(dragPointer);
            WindowManager.SavePosition(this);
        }

        /// <summary>Keeps the whole window inside its layer, so a resize or a larger UI scale can't push it out of reach.</summary>
        internal void KeepOnScreen()
        {
            var area = parent?.layout ?? Rect.zero;
            if (float.IsNaN(area.width) || area.width <= 0f || float.IsNaN(layout.width)) return;
            var x = style.left.keyword == StyleKeyword.Undefined ? style.left.value.value : resolvedStyle.left;
            var y = style.top.keyword == StyleKeyword.Undefined ? style.top.value.value : resolvedStyle.top;
            var inset = WindowManager.LeftInset;
            var left = Mathf.Clamp(x, inset, Mathf.Max(inset, area.width - layout.width));
            var top = Mathf.Clamp(y, 0f, Mathf.Max(0f, area.height - layout.height));
            if (!Mathf.Approximately(left, x)) style.left = left;
            if (!Mathf.Approximately(top, y)) style.top = top;
        }
    }
}
