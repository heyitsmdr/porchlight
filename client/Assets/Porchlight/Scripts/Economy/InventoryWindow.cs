using System;
using System.Collections.Generic;
using System.Linq;
using Porchlight.Client.UI;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client.Economy
{
    /// <summary>
    /// The inventory window (I), on the shared UI Toolkit window shell.
    /// Containers are listed on the left by where they are: carried (the
    /// backpack) and nearby (in reach right now, such as house storage at the
    /// front door). Storage out of reach is not listed; a separate view will
    /// search across all containers. The right side lists the chosen
    /// container's stacks.
    ///
    /// Drag a stack onto a container on the left to move it there, or onto a
    /// stack of the same type to merge them. With a number in the amount box,
    /// moves, merges, splits and sales take that many. Every change is an
    /// intent to the server, which checks reach and capacity itself.
    ///
    /// Right-clicking a stack opens a menu of what can be done with it, such
    /// as Place for a garden box in the backpack. Dragging a garden box from
    /// the backpack out of the window starts placing it in the world.
    /// </summary>
    public sealed class InventoryWindow : MonoBehaviour
    {
        const float DragThreshold = 4f;
        const string BoxItem = "garden_box";

        enum Sort { Name, Quantity, Weight }

        Holdings holdings;
        Transform player;
        Window window;
        Action<bool> beginPlacing; // true when a drag carries on into the world

        // The right-click menu on a stack, while it is open.
        VisualElement itemMenu;
        int itemMenuFrame;

        /// <summary>The inventory's window, for the rail.</summary>
        public Window Window => window;

        // Built once; refreshed in place so the search and amount fields keep focus.
        ScrollView containerList, rowList;
        TextField search, amount;
        Button stackAll, split, sell;
        Label status, capacity, reachHint;
        VisualElement capacityFill;
        Button nameHead, qtyHead, weightHead;

        long selectedContainer; // 0 picks the backpack
        long selectedItem;
        Sort sort = Sort.Name;
        bool descending;
        string reachKey = "";   // which containers and shop are in reach, to notice changes

        // Dragging a stack.
        long pressItem;
        int pressPointer;
        Vector2 pressPos;
        bool dragging;
        Label ghost;
        VisualElement dropHighlight;

        public void Bind(Holdings playerHoldings, Transform playerCharacter, Action<bool> placeGardenBoxes)
        {
            holdings = playerHoldings;
            player = playerCharacter;
            beginPlacing = placeGardenBoxes;
            holdings.Changed += Refresh;

            window = WindowManager.Register(new WindowSpec
            {
                Id = "inventory",
                Title = "Inventory",
                Icon = "box",
                Hotkey = Key.I,
                Position = new Vector2(60, 140),
                Size = new Vector2(660, 430),
            });
            Build();
            Refresh();
        }

        void OnDestroy()
        {
            if (holdings != null) holdings.Changed -= Refresh;
        }

        void Update()
        {
            UpdateItemMenu();
            if (window == null || !window.IsOpen) return;
            var key = ReachKey();
            if (key == reachKey) return;
            reachKey = key;
            Refresh();
        }

        string ReachKey()
        {
            var pos = player.position;
            var reach = string.Join(",", holdings.Containers.Where(c => holdings.CanReach(c, pos)).Select(c => c.Id));
            return reach + "|" + holdings.ShopAt(pos)?.Id;
        }

        // ---- Layout ----

        void Build()
        {
            var body = new VisualElement();
            body.AddToClassList("pl-inv");

            containerList = new ScrollView();
            containerList.AddToClassList("pl-inv__containers");
            body.Add(containerList);

            var pane = new VisualElement();
            pane.AddToClassList("pl-inv__pane");
            body.Add(pane);

            var toolbar = new VisualElement();
            toolbar.AddToClassList("pl-toolbar");
            search = new TextField();
            search.AddToClassList("pl-field");
            search.AddToClassList("pl-grow");
            search.textEdition.placeholder = "Search items";
            search.RegisterValueChangedCallback(_ => RefreshRows());
            toolbar.Add(search);
            toolbar.Add(Text("AMOUNT", "pl-toolbar__label"));
            amount = new TextField { maxLength = 7 };
            amount.AddToClassList("pl-field");
            amount.AddToClassList("pl-inv__amount");
            amount.textEdition.placeholder = "all";
            amount.DigitsOnly();
            amount.RegisterValueChangedCallback(_ => RefreshFooter());
            toolbar.Add(amount);
            stackAll = Btn("Stack all", () => holdings.StackAll(Current().Id));
            split = Btn("Split", SplitSelected);
            toolbar.Add(stackAll);
            toolbar.Add(split);
            pane.Add(toolbar);

            var head = new VisualElement();
            head.AddToClassList("pl-inv__head");
            head.AddToClassList("pl-inv__cols");
            nameHead = Head("ITEM", Sort.Name, "pl-inv__col-name");
            qtyHead = Head("QTY", Sort.Quantity, "pl-inv__col-num");
            weightHead = Head("WEIGHT", Sort.Weight, "pl-inv__col-weight");
            head.Add(nameHead);
            head.Add(qtyHead);
            head.Add(weightHead);
            pane.Add(head);

            rowList = new ScrollView();
            rowList.AddToClassList("pl-grow");
            pane.Add(rowList);

            var footer = new VisualElement();
            footer.AddToClassList("pl-inv__footer");
            var line = HStack();
            status = Text("", "pl-inv__status");
            sell = Btn("Sell", SellSelected, primary: true);
            sell.AddToClassList("pl-btn--small");
            capacity = Text("", "pl-dim");
            capacity.AddToClassList("pl-inv__capacity");
            line.Add(status);
            line.Add(sell);
            line.Add(capacity);
            footer.Add(line);
            var bar = new VisualElement();
            bar.AddToClassList("pl-bar");
            capacityFill = new VisualElement();
            capacityFill.AddToClassList("pl-bar__fill");
            bar.Add(capacityFill);
            footer.Add(bar);
            reachHint = Text("", "pl-inv__hint");
            footer.Add(reachHint);
            pane.Add(footer);

            window.Content.Add(body);
        }

        Button Head(string text, Sort key, string cls)
        {
            var b = new Button(() =>
            {
                descending = sort == key && !descending;
                sort = key;
                RefreshRows();
            }) { text = text };
            b.AddToClassList("pl-th");
            b.AddToClassList(cls);
            return b;
        }

        // ---- Refresh ----

        void Refresh()
        {
            if (window == null) return;
            // Only carried and nearby containers are listed, so walking away from
            // the selected one falls back to the backpack.
            var pos = player.position;
            if (holdings.Containers.Count > 0 && !holdings.Containers.Any(c => c.Id == selectedContainer && Listed(c, pos)))
                selectedContainer = (holdings.OfKind(ContainerKind.Backpack) ?? holdings.Containers[0]).Id;
            var sel = holdings.Item(selectedItem);
            if (sel == null || sel.ContainerId != selectedContainer) selectedItem = 0;
            RefreshContainers();
            RefreshRows();
        }

        void RefreshContainers()
        {
            containerList.Clear();
            if (holdings.Containers.Count == 0)
            {
                containerList.Add(Text("Nothing yet.", "pl-empty"));
                return;
            }
            var pos = player.position;
            var carried = holdings.Containers.Where(c => c.Kind == ContainerKind.Backpack).ToList();
            var nearby = holdings.Containers.Where(c => c.Kind != ContainerKind.Backpack && holdings.CanReach(c, pos)).ToList();
            Group("CARRIED", carried, null);
            Group("NEARBY", nearby, "Nothing in reach. Storage shows here when you stand by it.");
        }

        bool Listed(Container c, Vector3 pos) => c.Kind == ContainerKind.Backpack || holdings.CanReach(c, pos);

        void Group(string title, List<Container> containers, string emptyText)
        {
            if (containers.Count == 0 && emptyText == null) return;
            containerList.Add(Text(title, "pl-inv__group"));
            if (containers.Count == 0) containerList.Add(Text(emptyText, "pl-inv__group-empty"));
            foreach (var c in containers) containerList.Add(ContainerRow(c));
        }

        VisualElement ContainerRow(Container c)
        {
            var reachable = holdings.CanReach(c, player.position);
            var row = new VisualElement { userData = c };
            row.AddToClassList("pl-row");
            row.AddToClassList("pl-inv__container");
            row.EnableInClassList("pl-row--selected", c.Id == selectedContainer);
            row.EnableInClassList("pl-row--away", !reachable);

            var top = HStack();
            top.Add(Text(c.Name, "pl-inv__container-name"));
            var used = holdings.Used(c);
            var pct = c.CapacityG > 0 ? Mathf.RoundToInt(100f * used / c.CapacityG) : 0;
            top.Add(Text($"{pct}%", "pl-dim"));
            row.Add(top);
            row.Add(Text(Where(c, reachable), "pl-inv__container-sub"));

            row.RegisterCallback<ClickEvent>(_ =>
            {
                selectedContainer = c.Id;
                selectedItem = 0;
                RefreshContainers();
                RefreshRows();
            });
            return row;
        }

        static string Where(Container c, bool reachable) => c.Kind switch
        {
            ContainerKind.Backpack => "Carried, usable anywhere",
            ContainerKind.HouseStorage => reachable ? "At your front door" : "At home: walk to your front door",
            _ => reachable ? "In reach" : "Out of reach",
        };

        void RefreshRows()
        {
            rowList.Clear();
            var c = Current();
            if (c == null)
            {
                RefreshFooter();
                return;
            }
            var reachable = holdings.CanReach(c, player.position);
            var filter = (search.value ?? "").Trim();
            var stacks = holdings.In(c)
                .Where(it => filter.Length == 0 || holdings.Type(it.TypeId).Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
            stacks = sort switch
            {
                Sort.Quantity => stacks.OrderBy(it => it.Quantity),
                Sort.Weight => stacks.OrderBy(it => holdings.Type(it.TypeId).WeightG * it.Quantity),
                _ => stacks.OrderBy(it => holdings.Type(it.TypeId).Name),
            };
            var list = stacks.ToList();
            if (descending) list.Reverse();

            if (list.Count == 0)
                rowList.Add(Text(filter.Length > 0 ? "Nothing matches." : "Empty.", "pl-empty"));
            foreach (var it in list) rowList.Add(ItemRow(it, reachable));

            nameHead.text = "ITEM" + Arrow(Sort.Name);
            qtyHead.text = "QTY" + Arrow(Sort.Quantity);
            weightHead.text = "WEIGHT" + Arrow(Sort.Weight);
            RefreshFooter();
        }

        string Arrow(Sort key) => sort != key ? "" : descending ? "  ▼" : "  ▲";

        VisualElement ItemRow(Item it, bool reachable)
        {
            var type = holdings.Type(it.TypeId);
            var row = new VisualElement { userData = it };
            row.AddToClassList("pl-row");
            row.AddToClassList("pl-inv__cols");
            row.AddToClassList("pl-inv__item");
            row.EnableInClassList("pl-row--selected", it.Id == selectedItem);
            row.EnableInClassList("pl-row--away", !reachable);

            var name = HStack();
            name.AddToClassList("pl-inv__col-name");
            var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.AddToClassList("pl-swatch");
            swatch.style.backgroundColor = Swatch(it.TypeId);
            name.Add(swatch);
            name.Add(Text(type.Name, "pl-inv__item-name"));
            row.Add(name);
            row.Add(Text(it.Quantity.ToString("N0"), "pl-inv__col-num"));
            row.Add(Text(Units.Weight(type.WeightG * it.Quantity), "pl-inv__col-weight"));
            foreach (var child in row.Children()) child.pickingMode = PickingMode.Ignore;

            row.RegisterCallback<PointerDownEvent>(e => OnRowDown(e, row, it, reachable));
            row.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 1) OpenItemMenu(it, e.position);
            });
            row.RegisterCallback<PointerMoveEvent>(e => OnRowMove(e, row));
            row.RegisterCallback<PointerUpEvent>(e => OnRowUp(e, row));
            row.RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            return row;
        }

        void RefreshFooter()
        {
            var c = Current();
            if (c == null) return;
            var pos = player.position;
            var reachable = holdings.CanReach(c, pos);
            var used = holdings.Used(c);
            var fill = c.CapacityG > 0 ? Mathf.Clamp01(used / (float)c.CapacityG) : 0f;

            window.Context = $"{c.Name}  ·  {Units.Weight(used)} / {Units.Weight(c.CapacityG)}";
            capacity.text = $"{Units.Weight(used)} / {Units.Weight(c.CapacityG)}";
            capacityFill.style.width = Length.Percent(fill * 100f);
            capacityFill.EnableInClassList("pl-bar__fill--full", fill > 0.9f);

            var it = holdings.Item(selectedItem);
            var type = it != null ? holdings.Type(it.TypeId) : null;
            status.text = it == null
                ? "Drag a stack onto a container to move it, or onto a matching stack to merge."
                : $"{type.Name} × {it.Quantity:N0}  ·  {Units.Weight(type.WeightG * it.Quantity)}";

            stackAll.SetEnabled(reachable && holdings.In(c).Any());
            split.SetEnabled(reachable && it != null && it.Quantity > 1);

            // Selling happens from the backpack, at a shop that buys this item.
            var shop = holdings.ShopAt(pos);
            var offer = it != null ? shop?.Offers.FirstOrDefault(o => o.TypeId == it.TypeId && o.BuyPrice > 0) : null;
            var canSell = offer != null && c.Kind == ContainerKind.Backpack;
            sell.style.display = canSell ? DisplayStyle.Flex : DisplayStyle.None;
            if (canSell)
            {
                var n = MoveAmount(it) > 0 ? MoveAmount(it) : it.Quantity;
                sell.text = $"Sell {n:N0} for {n * offer.BuyPrice:N0} coins";
            }

            reachHint.text = reachable ? "" : $"Out of reach. {Where(c, false)} to use it.";
            reachHint.style.display = reachable ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // ---- Actions ----

        Container Current() => holdings.Containers.FirstOrDefault(c => c.Id == selectedContainer);

        void SplitSelected()
        {
            var it = holdings.Item(selectedItem);
            if (it == null || it.Quantity < 2) return;
            var n = MoveAmount(it);
            if (n <= 0 || n >= it.Quantity) n = it.Quantity / 2;
            holdings.Move(it.Id, n, it.ContainerId);
        }

        void SellSelected()
        {
            var it = holdings.Item(selectedItem);
            var shop = holdings.ShopAt(player.position);
            if (it == null || shop == null) return;
            holdings.Sell(shop.Id, it.Id, MoveAmount(it));
        }

        long Amount() => long.TryParse(amount.value, out var q) && q > 0 ? q : 0;

        /// <summary>How many of a stack an action takes: the amount box, or 0 for the whole stack.</summary>
        long MoveAmount(Item it)
        {
            var q = Amount();
            return q > 0 ? Math.Min(q, it.Quantity) : 0;
        }

        // ---- Right-click menu on a stack ----

        void OpenItemMenu(Item it, Vector2 position)
        {
            CloseItemMenu();
            var options = new List<(string label, Action action)>();
            if (it.TypeId == BoxItem)
            {
                if (InBackpack(it))
                    options.Add(("Place", () =>
                    {
                        WindowManager.Close(window);
                        beginPlacing?.Invoke(false);
                    }));
                else
                    options.Add(("Move it to your backpack to place it", null));
            }
            if (options.Count == 0) return;

            itemMenu = new VisualElement();
            itemMenu.AddToClassList("pl-ctx");
            itemMenu.AddToClassList(window.Spec.ThemeClass);
            itemMenu.Add(Text(holdings.Type(it.TypeId).Name, "pl-ctx__title"));
            foreach (var (label, action) in options)
            {
                if (action == null)
                {
                    itemMenu.Add(Text(label, "pl-ctx__note"));
                    continue;
                }
                var b = Btn(label, () =>
                {
                    CloseItemMenu();
                    action();
                });
                b.AddToClassList("pl-ctx__item");
                itemMenu.Add(b);
            }
            itemMenu.style.left = position.x;
            itemMenu.style.top = position.y;
            UiRoot.OverlayLayer.Add(itemMenu);
            itemMenuFrame = Time.frameCount;
        }

        bool InBackpack(Item it) =>
            holdings.Containers.FirstOrDefault(c => c.Id == it.ContainerId)?.Kind == ContainerKind.Backpack;

        void CloseItemMenu()
        {
            itemMenu?.RemoveFromHierarchy();
            itemMenu = null;
        }

        // A click anywhere outside the menu, Esc, or the window closing shuts it.
        void UpdateItemMenu()
        {
            if (itemMenu == null || Time.frameCount == itemMenuFrame) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (!window.IsOpen || (kb != null && kb.escapeKey.wasPressedThisFrame))
            {
                CloseItemMenu();
                return;
            }
            if (mouse == null || !(mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return;
            var panel = itemMenu.panel;
            if (panel == null) return;
            var screen = mouse.position.ReadValue();
            var p = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            if (!itemMenu.worldBound.Contains(p)) CloseItemMenu();
        }

        // ---- Drag and drop ----

        void OnRowDown(PointerDownEvent e, VisualElement row, Item it, bool reachable)
        {
            if (e.button != 0) return;
            selectedItem = it.Id;
            foreach (var r in rowList.Children()) r.EnableInClassList("pl-row--selected", r == row);
            RefreshFooter();
            if (!reachable) return;
            pressItem = it.Id;
            pressPointer = e.pointerId;
            pressPos = e.position;
            row.CapturePointer(e.pointerId);
        }

        void OnRowMove(PointerMoveEvent e, VisualElement row)
        {
            if (pressItem == 0 || !row.HasPointerCapture(pressPointer)) return;
            if (!dragging && ((Vector2)e.position - pressPos).magnitude < DragThreshold) return;

            var it = holdings.Item(pressItem);
            if (it == null) return;
            if (!dragging)
            {
                dragging = true;
                var n = MoveAmount(it) > 0 ? MoveAmount(it) : it.Quantity;
                ghost = Text($"{holdings.Type(it.TypeId).Name} × {n:N0}", "pl-drag-ghost");
                ghost.pickingMode = PickingMode.Ignore;
                UiRoot.OverlayLayer.Add(ghost);
            }
            // A garden box dragged out of the window goes on into the world, to be placed there.
            if (it.TypeId == BoxItem && InBackpack(it) && !window.worldBound.Contains(e.position))
            {
                if (row.HasPointerCapture(pressPointer)) row.ReleasePointer(pressPointer);
                EndDrag();
                beginPlacing?.Invoke(true);
                return;
            }
            ghost.style.left = e.position.x + 14;
            ghost.style.top = e.position.y + 6;
            SetDropHighlight(DropTargetAt(e.position, it));
        }

        void OnRowUp(PointerUpEvent e, VisualElement row)
        {
            if (pressItem == 0) return;
            var from = holdings.Item(pressItem);
            if (dragging && from != null)
            {
                var target = DropTargetAt(e.position, from);
                var amountToMove = MoveAmount(from);
                switch (target?.userData)
                {
                    case Item into when into.TypeId == from.TypeId:
                        holdings.Move(from.Id, amountToMove, into.ContainerId, into.Id);
                        break;
                    case Item other when other.ContainerId != from.ContainerId:
                        holdings.Move(from.Id, amountToMove, other.ContainerId);
                        break;
                    case Container c when c.Id != from.ContainerId:
                        holdings.Move(from.Id, amountToMove, c.Id);
                        break;
                }
            }
            if (row.HasPointerCapture(pressPointer)) row.ReleasePointer(pressPointer);
            EndDrag();
        }

        void EndDrag()
        {
            pressItem = 0;
            dragging = false;
            ghost?.RemoveFromHierarchy();
            ghost = null;
            SetDropHighlight(null);
        }

        /// <summary>The container row or stack row under a panel position that would accept <paramref name="from"/>, or null.</summary>
        VisualElement DropTargetAt(Vector2 position, Item from)
        {
            var picked = window.panel?.Pick(position);
            for (var e = picked; e != null; e = e.parent)
            {
                switch (e.userData)
                {
                    case Container c:
                        return c.Id != from.ContainerId && holdings.CanReach(c, player.position) ? e : null;
                    case Item it:
                        var c2 = holdings.Containers.FirstOrDefault(x => x.Id == it.ContainerId);
                        var ok = it.Id != from.Id && c2 != null && holdings.CanReach(c2, player.position) &&
                                 (it.TypeId == from.TypeId || it.ContainerId != from.ContainerId);
                        return ok ? e : null;
                }
            }
            return null;
        }

        void SetDropHighlight(VisualElement target)
        {
            if (dropHighlight == target) return;
            dropHighlight?.RemoveFromClassList("pl-drop-target");
            dropHighlight = target;
            dropHighlight?.AddToClassList("pl-drop-target");
        }

        // ---- Small builders ----

        /// <summary>A muted colour per item type, so stacks are easy to tell apart until items have icons.</summary>
        static Color Swatch(string typeId)
        {
            unchecked
            {
                var h = 17;
                foreach (var ch in typeId) h = h * 31 + ch;
                return Color.HSVToRGB((h & 0xFFFF) / 65535f, 0.38f, 0.62f);
            }
        }

        static Label Text(string text, string cls)
        {
            var label = new Label(text);
            if (!string.IsNullOrEmpty(cls)) label.AddToClassList(cls);
            return label;
        }

        static VisualElement HStack()
        {
            var e = new VisualElement();
            e.AddToClassList("pl-hstack");
            return e;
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
