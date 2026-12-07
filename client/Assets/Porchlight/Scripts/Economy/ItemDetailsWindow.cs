using System.Collections.Generic;
using System.Linq;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client.Economy
{
    /// <summary>
    /// The details of one item type, opened with Details on an item's
    /// right-click menu, in a window or in the world. On the left, a model of
    /// the item that the player turns by dragging; on the right, its name,
    /// description and properties. Opening it for another item replaces
    /// the one shown.
    ///
    /// Properties are listed by <see cref="Properties"/>: a new property of
    /// item types needs only a row there.
    /// </summary>
    public sealed class ItemDetailsWindow : MonoBehaviour
    {
        Holdings holdings;
        Window window;
        ModelPreview preview;
        Label title, description;
        VisualElement properties;
        string typeId;

        public Window Window => window;

        public void Bind(Holdings playerHoldings)
        {
            holdings = playerHoldings;
            holdings.Changed += Refresh;

            window = WindowManager.Register(new WindowSpec
            {
                Id = "item-details",
                Title = "Item details",
                Icon = "info",
                Theme = "inventory",
                Position = new Vector2(740, 140),
                Size = new Vector2(600, 380),
            });
            window.Opened += () => preview.Active = true;
            window.Closed += () => preview.Active = false;
            Build();
        }

        void OnDestroy()
        {
            if (holdings != null) holdings.Changed -= Refresh;
        }

        /// <summary>Opens the window on an item type, or brings it to the front showing that type.</summary>
        public void Show(string itemTypeId)
        {
            if (string.IsNullOrEmpty(itemTypeId)) return;
            if (itemTypeId != typeId)
            {
                typeId = itemTypeId;
                preview.Show(parent => ItemModels.Build(itemTypeId, parent));
            }
            Refresh();
            WindowManager.Open(window);
        }

        void Build()
        {
            var body = new VisualElement();
            body.AddToClassList("pl-details");

            var stage = new VisualElement();
            stage.AddToClassList("pl-details__stage");
            preview = new ModelPreview();
            stage.Add(preview);
            var hint = new Label("Drag to turn  ·  Scroll to zoom  ·  Double-click to reset") { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("pl-details__hint");
            stage.Add(hint);
            body.Add(stage);

            var info = new ScrollView();
            info.AddToClassList("pl-details__info");
            title = new Label();
            title.AddToClassList("pl-details__name");
            description = new Label();
            description.AddToClassList("pl-details__description");
            var heading = new Label("PROPERTIES");
            heading.AddToClassList("pl-inv__group");
            heading.AddToClassList("pl-details__heading");
            properties = new VisualElement();
            properties.AddToClassList("pl-details__props");
            info.Add(title);
            info.Add(description);
            info.Add(heading);
            info.Add(properties);
            body.Add(info);

            window.Content.Add(body);
        }

        void Refresh()
        {
            if (window == null || typeId == null) return;
            var type = holdings.Type(typeId);
            title.text = type.Name;
            description.text = string.IsNullOrEmpty(type.Description) ? "No description yet." : type.Description;
            properties.Clear();
            foreach (var (label, value) in Properties(type))
            {
                var row = new VisualElement();
                row.AddToClassList("pl-details__prop");
                var l = new Label(label);
                l.AddToClassList("pl-details__prop-label");
                var v = new Label(value);
                v.AddToClassList("pl-details__prop-value");
                row.Add(l);
                row.Add(v);
                properties.Add(row);
            }
        }

        /// <summary>Every property of an item type the player sees, as label and value, in display order.</summary>
        IEnumerable<(string, string)> Properties(ItemType type)
        {
            yield return ("Weight", Units.Weight(type.WeightG) + " each");
            yield return ("Stackable", type.Stackable ? "Yes" : "No, one per stack");
            yield return ("Placeable", type.Placeable ? "Yes, on your plot" : "No");

            var held = holdings.Containers.Select(c => (c, n: holdings.In(c).Where(it => it.TypeId == type.Id).Sum(it => it.Quantity)))
                .Where(x => x.n > 0).ToList();
            yield return ("You have", held.Count == 0
                ? "None"
                : string.Join(", ", held.Select(x => $"{x.n:N0} in {x.c.Name.ToLowerInvariant()}")));

            foreach (var shop in holdings.Shops)
            foreach (var offer in shop.Offers.Where(o => o.TypeId == type.Id))
            {
                if (offer.SellPrice > 0) yield return ($"Sold at {shop.Name}", Coins(offer.SellPrice));
                if (offer.BuyPrice > 0) yield return ($"{shop.Name} pays", Coins(offer.BuyPrice));
            }
        }

        static string Coins(long n) => n == 1 ? "1 coin" : $"{n:N0} coins";
    }
}
