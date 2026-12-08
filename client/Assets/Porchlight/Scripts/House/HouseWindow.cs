using System;
using System.Linq;
using Porchlight.Client.Economy;
using Porchlight.Client.Maps;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client.House
{
    /// <summary>
    /// The House window, open while the player is inside a house. It pops
    /// up on the way in and closes on the way out; closed with its X, the
    /// rail's house button (shown only while inside) brings it back. On the
    /// left a model of the house, or of the player's character while the
    /// Character tab is picked; on the right the house's storage, and the
    /// character's look (a placeholder until appearances are saved on the
    /// server). Exit house walks back out, as does holding a movement key.
    /// </summary>
    public sealed class HouseWindow : MonoBehaviour
    {
        enum Tab { House, Character }

        HouseVisit visit;
        Holdings holdings;
        Window inventory;
        Window window;
        ModelPreview preview;
        Label title, description, capacityText;
        VisualElement capacityFill, storageList;
        VisualElement houseSection, characterSection;
        Button houseTab, characterTab;
        Tab tab = Tab.House;
        string shownModel; // what the preview holds: a house size, or "character"

        public Window Window => window;

        public void Bind(HouseVisit houseVisit, Holdings playerHoldings, Window inventoryWindow)
        {
            visit = houseVisit;
            holdings = playerHoldings;
            inventory = inventoryWindow;

            window = WindowManager.Register(new WindowSpec
            {
                Id = "house",
                Title = "House",
                Icon = "home",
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
            holdings.Changed += Refresh;
        }

        void OnDestroy()
        {
            if (visit != null)
            {
                visit.Entered -= OnEntered;
                visit.Left -= OnLeft;
                visit.Updated -= Refresh;
            }
            if (holdings != null) holdings.Changed -= Refresh;
        }

        void OnEntered()
        {
            if (!visit.IsInsideHouse) return; // a town building has its own window
            tab = Tab.House;
            WindowManager.Open(window);
        }

        void OnLeft() => WindowManager.Close(window);

        /// <summary>Opens the window while inside; outside it stays shut.</summary>
        public void Toggle()
        {
            if (visit.IsInsideHouse || window.IsOpen) WindowManager.Toggle(window);
        }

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
            title = new Label();
            title.AddToClassList("pl-details__name");
            description = new Label();
            description.AddToClassList("pl-details__description");
            info.Add(title);
            info.Add(description);

            var tabs = new VisualElement();
            tabs.AddToClassList("pl-chips");
            tabs.AddToClassList("pl-house__tabs");
            houseTab = Chip("House", () => SetTab(Tab.House));
            characterTab = Chip("Character", () => SetTab(Tab.Character));
            tabs.Add(houseTab);
            tabs.Add(characterTab);
            info.Add(tabs);

            houseSection = new VisualElement();
            houseSection.Add(Heading("HOUSE STORAGE"));
            var capacity = new VisualElement();
            capacity.AddToClassList("pl-house__capacity");
            capacityText = new Label();
            capacityText.AddToClassList("pl-details__prop-label");
            capacity.Add(capacityText);
            var bar = new VisualElement();
            bar.AddToClassList("pl-bar");
            capacityFill = new VisualElement();
            capacityFill.AddToClassList("pl-bar__fill");
            bar.Add(capacityFill);
            capacity.Add(bar);
            houseSection.Add(capacity);
            storageList = new VisualElement();
            storageList.AddToClassList("pl-details__props");
            houseSection.Add(storageList);
            var open = Btn("Open inventory", () => WindowManager.Open(inventory));
            open.AddToClassList("pl-btn--small");
            open.AddToClassList("pl-house__inline-btn");
            houseSection.Add(open);
            info.Add(houseSection);

            characterSection = new VisualElement();
            characterSection.Add(Heading("YOUR LOOK"));
            var look = new VisualElement();
            look.AddToClassList("pl-details__props");
            foreach (var part in CharacterView.DefaultLook)
            {
                var split = part.Split('_');
                look.Add(Prop(split[0], split.Length > 1 ? Spaced(split[1]) : "-"));
            }
            characterSection.Add(look);
            var soon = new Label("Changing hair, clothes and colours is coming soon. Everyone wears this look for now.");
            soon.AddToClassList("pl-details__description");
            soon.AddToClassList("pl-house__note");
            characterSection.Add(soon);
            var customize = Btn("Customize", null);
            customize.SetEnabled(false);
            customize.AddToClassList("pl-btn--small");
            customize.AddToClassList("pl-house__inline-btn");
            characterSection.Add(customize);
            info.Add(characterSection);

            body.Add(info);
            window.Content.Add(body);

            var footer = new VisualElement();
            footer.AddToClassList("pl-inv__footer");
            footer.AddToClassList("pl-hstack");
            var status = new Label("Hold W, A, S or D to walk out that way.");
            status.AddToClassList("pl-inv__status");
            footer.Add(status);
            footer.Add(Btn("Exit house", () => visit.Leave(), primary: true));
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
            var plot = visit.Plot;
            title.text = plot != null ? plot.Address : "Home";
            window.Context = plot != null && plot.IsHome ? "Your house" : "";
            description.text = "Warm and quiet. Smoke rises from your chimney while you're in, so the street knows you're home.";

            houseTab.EnableInClassList("pl-chip--on", tab == Tab.House);
            characterTab.EnableInClassList("pl-chip--on", tab == Tab.Character);
            houseSection.style.display = tab == Tab.House ? DisplayStyle.Flex : DisplayStyle.None;
            characterSection.style.display = tab == Tab.Character ? DisplayStyle.Flex : DisplayStyle.None;

            var size = plot != null ? plot.HouseSize : HouseSize.S;
            var model = tab == Tab.Character ? "character" : size.ToString();
            if (model != shownModel)
            {
                shownModel = model;
                if (tab == Tab.Character)
                    preview.Show(parent => CharacterView.Create(parent).gameObject);
                else
                    preview.Show(parent => BuildHouse(parent, size));
            }

            RefreshStorage();
        }

        // The house as it stands on the street: lived in, porch light on and the chimney going.
        static GameObject BuildHouse(Transform parent, HouseSize size)
        {
            var house = HouseView.Create(parent, HouseSizes.Footprint(size));
            house.SetOccupied(true);
            house.SetPorchLight(true);
            return house.gameObject;
        }

        void RefreshStorage()
        {
            storageList.Clear();
            var storage = holdings.OfKind(ContainerKind.HouseStorage);
            if (storage == null)
            {
                capacityText.text = "No storage here.";
                return;
            }
            var used = holdings.Used(storage);
            capacityText.text = $"{Units.Weight(used)} of {Units.Weight(storage.CapacityG)}";
            var full = storage.CapacityG > 0 ? Mathf.Clamp01((float)used / storage.CapacityG) : 0f;
            capacityFill.style.width = Length.Percent(full * 100f);
            capacityFill.EnableInClassList("pl-bar__fill--full", full >= 1f);

            var items = holdings.In(storage).OrderBy(it => holdings.Type(it.TypeId).Name).ToList();
            if (items.Count == 0)
            {
                var empty = new Label("Nothing stored yet. Drag things here from your backpack in the inventory.");
                empty.AddToClassList("pl-details__description");
                empty.AddToClassList("pl-house__note");
                storageList.Add(empty);
            }
            foreach (var it in items)
            {
                var type = holdings.Type(it.TypeId);
                storageList.Add(Prop(type.Name, $"{it.Quantity:N0}  ·  {Units.Weight(type.WeightG * it.Quantity)}"));
            }
        }

        static VisualElement Prop(string label, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("pl-details__prop");
            var l = new Label(label);
            l.AddToClassList("pl-details__prop-label");
            var v = new Label(value);
            v.AddToClassList("pl-details__prop-value");
            row.Add(l);
            row.Add(v);
            return row;
        }

        static Label Heading(string text)
        {
            var heading = new Label(text);
            heading.AddToClassList("pl-inv__group");
            heading.AddToClassList("pl-details__heading");
            return heading;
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

        // "ShortHair" style part names read better with spaces.
        static string Spaced(string name) =>
            string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + c : c.ToString()));
    }
}
