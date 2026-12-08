using System;
using Porchlight.Client.House;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using UnityEngine;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client.Mail
{
    /// <summary>
    /// The Post Office window, open while the player is inside the post
    /// office. Like the House window it pops up on the way in and closes on
    /// the way out, and its rail button shows only while inside. On the left
    /// a model of the post office; on the right its services in tabs: the
    /// mail queue and the counter. Both are placeholders until the post
    /// office has duties on the server. Leave walks back out, as does
    /// holding a movement key.
    /// </summary>
    public sealed class PostOfficeWindow : MonoBehaviour
    {
        public const string BuildingId = "post-office";
        static readonly Vector2 ModelSize = new Vector2(10f, 8f);

        enum Tab { Queue, Counter }

        HouseVisit visit;
        Window window;
        ModelPreview preview;
        Label title;
        VisualElement queueSection, counterSection;
        Button queueTab, counterTab;
        Tab tab = Tab.Queue;
        bool modelShown;

        public Window Window => window;

        /// <summary>Whether the player is inside the post office.</summary>
        public bool Inside => visit != null && visit.InsideBuildingId == BuildingId;

        public void Bind(HouseVisit houseVisit)
        {
            visit = houseVisit;
            window = WindowManager.Register(new WindowSpec
            {
                Id = "post-office",
                Title = "Post Office",
                Icon = "town",
                Position = new Vector2(760, 110),
                Size = new Vector2(640, 430),
            });
            window.Opened += () =>
            {
                Refresh();
                preview.Active = true;
            };
            window.Closed += () => preview.Active = false;
            Build();

            visit.Entered += OnEntered;
            visit.Left += OnLeft;
            visit.Updated += Refresh;
        }

        void OnDestroy()
        {
            if (visit == null) return;
            visit.Entered -= OnEntered;
            visit.Left -= OnLeft;
            visit.Updated -= Refresh;
        }

        void OnEntered()
        {
            if (!Inside) return;
            tab = Tab.Queue;
            WindowManager.Open(window);
        }

        void OnLeft() => WindowManager.Close(window);

        void Build()
        {
            var body = new VisualElement();
            body.AddToClassList("pl-details");
            body.AddToClassList("pl-grow");

            var stage = new VisualElement();
            stage.AddToClassList("pl-details__stage");
            preview = new ModelPreview();
            stage.Add(preview);
            var hint = new Label("Drag to turn  ·  Scroll to zoom") { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("pl-details__hint");
            stage.Add(hint);
            body.Add(stage);

            var info = new ScrollView();
            info.AddToClassList("pl-details__info");
            title = new Label("Post Office");
            title.AddToClassList("pl-details__name");
            info.Add(title);
            var description = new Label("Every letter on the street passes through here on its way to a mailbox.");
            description.AddToClassList("pl-details__description");
            info.Add(description);

            var tabs = new VisualElement();
            tabs.AddToClassList("pl-chips");
            tabs.AddToClassList("pl-house__tabs");
            queueTab = Chip("Mail queue", () => SetTab(Tab.Queue));
            counterTab = Chip("Counter", () => SetTab(Tab.Counter));
            tabs.Add(queueTab);
            tabs.Add(counterTab);
            info.Add(tabs);

            queueSection = new VisualElement();
            queueSection.Add(Heading("MAIL QUEUE"));
            queueSection.Add(Note("Letters waiting to go out, and those on their way, will be listed here. Coming soon."));
            info.Add(queueSection);

            counterSection = new VisualElement();
            counterSection.Add(Heading("COUNTER"));
            counterSection.Add(Note("Other post office services will be handled at the counter. Coming soon."));
            info.Add(counterSection);

            body.Add(info);
            window.Content.Add(body);

            var footer = new VisualElement();
            footer.AddToClassList("pl-inv__footer");
            footer.AddToClassList("pl-hstack");
            var status = new Label("Hold W, A, S or D to walk out that way.");
            status.AddToClassList("pl-inv__status");
            footer.Add(status);
            footer.Add(Btn("Leave", () => visit.Leave(), primary: true));
            window.Content.Add(footer);
        }

        void SetTab(Tab t)
        {
            tab = t;
            Refresh();
        }

        void Refresh()
        {
            if (window == null || !window.IsOpen) return;
            var building = visit.Building;
            title.text = building != null ? building.Name : "Post Office";
            queueTab.EnableInClassList("pl-chip--on", tab == Tab.Queue);
            counterTab.EnableInClassList("pl-chip--on", tab == Tab.Counter);
            queueSection.style.display = tab == Tab.Queue ? DisplayStyle.Flex : DisplayStyle.None;
            counterSection.style.display = tab == Tab.Counter ? DisplayStyle.Flex : DisplayStyle.None;
            if (!modelShown)
            {
                modelShown = true;
                preview.Show(parent => BuildingView.Create(parent, ModelSize, BuildingId, "Post Office", nameplate: false).gameObject);
            }
        }

        static Label Heading(string text)
        {
            var heading = new Label(text);
            heading.AddToClassList("pl-inv__group");
            heading.AddToClassList("pl-details__heading");
            return heading;
        }

        static Label Note(string text)
        {
            var note = new Label(text);
            note.AddToClassList("pl-details__description");
            note.AddToClassList("pl-house__note");
            return note;
        }

        static Button Chip(string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("pl-chip");
            return b;
        }

        static Button Btn(string text, Action click, bool primary = false)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("pl-btn");
            if (primary) b.AddToClassList("pl-btn--primary");
            return b;
        }
    }
}
