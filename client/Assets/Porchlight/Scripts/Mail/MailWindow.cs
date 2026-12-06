using System;
using System.Collections.Generic;
using System.Linq;
using Porchlight.Client.Economy;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client.Mail
{
    /// <summary>
    /// The mail window (M, or double-click the mailbox), on the shared UI
    /// Toolkit window shell: letters in the mailbox on the left, the open
    /// letter or a new one on the right. Letters can be read anywhere;
    /// sending and taking attached items need the player at their mailbox,
    /// which the server checks. Also drives the player's own mailbox: it
    /// tells the server while this window is open, and makes that mailbox
    /// the one that can be clicked. The server decides the flag and door
    /// everyone sees.
    /// </summary>
    public sealed class MailWindow : MonoBehaviour
    {
        const int MaxBody = 500;
        const int MaxAttachments = 4;

        Mailbox mailbox;
        Holdings holdings;
        NeighborhoodView neighborhood;
        Transform player;
        HouseView homeHouse;       // the player's house, whose mailbox can be clicked
        Interactable homeTarget;   // makes that mailbox clickable

        Window window;

        /// <summary>The mail window, for the rail.</summary>
        public Window Window => window;
        ScrollView list;
        VisualElement pane;
        bool atMailbox;

        long selected;     // letter being read, or 0
        bool writing;      // the right side shows a new letter
        int toHouse;       // house number the new letter goes to, or 0
        string body = "";
        readonly Dictionary<long, string> attach = new Dictionary<long, string>(); // backpack item ID to quantity text

        // Controls that change with the player's reach, updated without a rebuild.
        Button takeButton, sendButton;
        Label hint, counter;
        VisualElement attachRows;
        readonly List<Button> recipientChips = new List<Button>();

        public void Bind(Mailbox playerMailbox, Holdings playerHoldings, NeighborhoodView neighborhoodView, Transform playerCharacter)
        {
            mailbox = playerMailbox;
            holdings = playerHoldings;
            neighborhood = neighborhoodView;
            player = playerCharacter;
            mailbox.Changed += OnMailChanged;
            holdings.Changed += OnHoldingsChanged;

            window = WindowManager.Register(new WindowSpec
            {
                Id = "mail",
                Title = "Mail",
                Icon = "mail",
                Hotkey = Key.M,
                Position = new Vector2(340, 120),
                Size = new Vector2(720, 460),
            });
            window.AddHeaderButton("New letter", ShowCompose);

            var split = new VisualElement();
            split.AddToClassList("pl-mail");
            list = new ScrollView();
            list.AddToClassList("pl-mail__list");
            pane = new VisualElement();
            pane.AddToClassList("pl-mail__pane");
            split.Add(list);
            split.Add(pane);
            window.Content.Add(split);

            atMailbox = holdings.AtDoor(player.position);
            RefreshList();
            RefreshPane();
        }

        void OnDestroy()
        {
            if (mailbox != null) mailbox.Changed -= OnMailChanged;
            if (holdings != null) holdings.Changed -= OnHoldingsChanged;
        }

        /// <summary>Opens the window on the list of letters.</summary>
        public void ShowLetters()
        {
            writing = false;
            WindowManager.Open(window);
            RefreshList();
            RefreshPane();
        }

        /// <summary>Opens the window on a new letter.</summary>
        public void ShowCompose()
        {
            StartWriting();
            WindowManager.Open(window);
            RefreshList();
            RefreshPane();
        }

        void Update()
        {
            if (window == null) return;
            BindHomeMailbox();
            // The server decides how the mailbox looks to everyone (see PlotView).
            mailbox.SetInUse(window.IsOpen);

            var reach = holdings.AtDoor(player.position);
            if (reach == atMailbox) return;
            atMailbox = reach;
            UpdateReach();
        }

        /// <summary>
        /// Makes the player's own mailbox interactable: double-click checks
        /// mail, right-click offers Check Mail and Send Mail. Follows the home
        /// if it changes or the street is rebuilt.
        /// </summary>
        void BindHomeMailbox()
        {
            var house = neighborhood != null && neighborhood.Home != null ? neighborhood.Home.House : null;
            if (house == homeHouse) return;
            if (homeTarget != null) Destroy(homeTarget);
            homeHouse = house;
            homeTarget = null;
            if (house == null || house.Mailbox == null) return;

            homeTarget = house.Mailbox.AddComponent<Interactable>();
            homeTarget.Title = "Your mailbox";
            homeTarget.Primary = ShowLetters;
            homeTarget.BuildMenu = items =>
            {
                var unread = mailbox.UnreadCount;
                items.Add(new MenuOption(unread > 0 ? $"Check Mail ({unread} new)" : "Check Mail", ShowLetters));
                items.Add(new MenuOption("Send Mail", ShowCompose));
            };
        }

        void OnMailChanged()
        {
            if (selected != 0 && mailbox.Letter(selected) == null) selected = 0;
            RefreshList();
            if (!writing) RefreshPane(); // don't throw away a letter being written
            else UpdateReach();
        }

        void OnHoldingsChanged()
        {
            if (writing && attachRows != null) BuildAttachRows();
            UpdateSendState();
        }

        // ---- Letter list ----

        void RefreshList()
        {
            list.Clear();
            var any = false;
            foreach (var l in mailbox.Letters)
            {
                any = true;
                list.Add(LetterRow(l));
            }
            if (!any) list.Add(Text("No mail yet.", "pl-empty"));
        }

        VisualElement LetterRow(Letter l)
        {
            var row = new VisualElement();
            row.AddToClassList("pl-row");
            row.EnableInClassList("pl-row--selected", !writing && l.Id == selected);
            row.EnableInClassList("pl-mail__row--unread", !l.Read);

            var top = HStack();
            top.Add(Text(l.FromName, "pl-mail__from"));
            top.Add(Text(When(l.DeliveredAtMs), "pl-dim"));
            row.Add(top);

            var bottom = HStack();
            if (!l.Read) bottom.Add(Dot());
            bottom.Add(Text(Preview(l), "pl-mail__preview"));
            row.Add(bottom);

            row.RegisterCallback<ClickEvent>(_ => Select(l.Id));
            return row;
        }

        void Select(long id)
        {
            selected = id;
            writing = false;
            mailbox.Open(id);
            RefreshList();
            RefreshPane();
        }

        string Preview(Letter l)
        {
            var text = (l.Body ?? "").Trim().Replace('\n', ' ');
            if (text.Length > 60) text = text.Substring(0, 60).TrimEnd() + "…";
            if (text.Length == 0 && l.Items.Count > 0) return ItemsText(l);
            return text.Length == 0 ? "(no message)" : text;
        }

        string ItemsText(Letter l) =>
            string.Join(", ", l.Items.Select(it => $"{holdings.Type(it.TypeId).Name} × {it.Quantity}"));

        // ---- Right-hand pane ----

        void RefreshPane()
        {
            pane.Clear();
            takeButton = sendButton = null;
            hint = counter = null;
            attachRows = null;
            recipientChips.Clear();

            if (writing) BuildCompose();
            else if (mailbox.Letter(selected) is { } letter) BuildLetter(letter);
            else pane.Add(Text("Pick a letter to read it.", "pl-empty"));
            UpdateReach();
        }

        void BuildLetter(Letter l)
        {
            pane.Add(Text(l.FromName, "pl-title"));
            var from = string.IsNullOrEmpty(l.FromAddress) ? "" : l.FromAddress + "  ·  ";
            pane.Add(Text($"{from}Arrived {When(l.DeliveredAtMs)}", "pl-dim"));

            var scroll = new ScrollView();
            scroll.AddToClassList("pl-mail__body");
            scroll.Add(Text(string.IsNullOrEmpty(l.Body) ? "(no message)" : l.Body, "pl-mail__text"));
            pane.Add(scroll);

            if (l.Items.Count > 0)
            {
                pane.Add(Text("ENCLOSED", "pl-caps"));
                var tags = new VisualElement();
                tags.AddToClassList("pl-chips");
                foreach (var it in l.Items) tags.Add(Text($"{holdings.Type(it.TypeId).Name} × {it.Quantity}", "pl-tag"));
                pane.Add(tags);
            }

            var actions = Actions();
            if (!string.IsNullOrEmpty(l.FromAddress))
            {
                actions.Add(Btn("Reply", () =>
                {
                    StartWriting();
                    toHouse = HouseNumber(l.FromAddress);
                    RefreshList();
                    RefreshPane();
                }, primary: true));
            }
            if (l.Items.Count > 0) actions.Add(takeButton = Btn("Take items", () => mailbox.TakeItems(l.Id)));
            hint = Text("", "pl-mail__hint");
            hint.style.marginLeft = 10;
            actions.Add(hint);
            var toss = Btn("Throw away", () => mailbox.Delete(l.Id));
            toss.SetEnabled(l.Items.Count == 0);
            toss.tooltip = l.Items.Count > 0 ? "Take the items out first" : "";
            actions.Add(toss);
            pane.Add(actions);
        }

        void BuildCompose()
        {
            pane.Add(Text("New letter", "pl-title"));

            pane.Add(Text("TO", "pl-caps"));
            var neighbors = neighborhood.Plots
                .Where(p => !string.IsNullOrEmpty(p.OwnerId) && !p.IsHome)
                .OrderBy(p => p.HouseNumber).ToList();
            if (neighbors.Count == 0) pane.Add(Text("Nobody else lives on your street yet.", "pl-dim"));
            var chips = new VisualElement();
            chips.AddToClassList("pl-chips");
            foreach (var p in neighbors)
            {
                var number = p.HouseNumber;
                var chip = new Button { text = $"{number}  {p.OwnerName}", userData = number };
                chip.AddToClassList("pl-chip");
                chip.clicked += () =>
                {
                    toHouse = number;
                    UpdateChips();
                    UpdateSendState();
                };
                recipientChips.Add(chip);
                chips.Add(chip);
            }
            pane.Add(chips);
            UpdateChips();

            var messageHead = HStack();
            messageHead.Add(Text("MESSAGE", "pl-caps"));
            messageHead.Add(new VisualElement { pickingMode = PickingMode.Ignore, style = { flexGrow = 1 } });
            counter = Text("", "pl-dim");
            messageHead.Add(counter);
            pane.Add(messageHead);
            var message = new TextField { multiline = true, maxLength = MaxBody, value = body };
            message.AddToClassList("pl-field");
            message.AddToClassList("pl-mail__message");
            message.RegisterValueChangedCallback(e =>
            {
                body = e.newValue ?? "";
                UpdateSendState();
            });
            pane.Add(message);

            pane.Add(Text("ENCLOSE FROM YOUR BACKPACK", "pl-caps"));
            var attachScroll = new ScrollView();
            attachScroll.AddToClassList("pl-mail__attach");
            attachRows = attachScroll.contentContainer;
            pane.Add(attachScroll);
            BuildAttachRows();

            var actions = Actions();
            hint = Text("", "pl-mail__hint");
            actions.Add(hint);
            actions.Add(Btn("Cancel", () =>
            {
                writing = false;
                RefreshList();
                RefreshPane();
            }));
            actions.Add(sendButton = Btn("Send", SendLetter, primary: true));
            pane.Add(actions);

            message.schedule.Execute(() => message.Focus());
        }

        void BuildAttachRows()
        {
            attachRows.Clear();
            var stacks = BackpackStacks();
            if (stacks.Count == 0) attachRows.Add(Text("Your backpack is empty.", "pl-dim"));
            foreach (var it in stacks)
            {
                var row = new VisualElement();
                row.AddToClassList("pl-mail__attach-row");
                var name = Text(holdings.Type(it.TypeId).Name, "pl-grow");
                row.Add(name);
                row.Add(Text($"have {it.Quantity}", "pl-dim"));

                attach.TryGetValue(it.Id, out var text);
                var qty = new TextField { maxLength = 7, value = text ?? "" };
                qty.AddToClassList("pl-field");
                qty.AddToClassList("pl-mail__qty");
                var id = it.Id;
                qty.DigitsOnly();
                qty.RegisterValueChangedCallback(_ =>
                {
                    attach[id] = qty.value;
                    UpdateSendState();
                });
                row.Add(qty);
                var quantity = it.Quantity;
                var all = Btn("All", () => qty.value = quantity.ToString());
                all.AddToClassList("pl-btn--small");
                row.Add(all);
                attachRows.Add(row);
            }
        }

        void UpdateChips()
        {
            foreach (var chip in recipientChips) chip.EnableInClassList("pl-chip--on", (int)chip.userData == toHouse);
        }

        void SendLetter()
        {
            var items = Attachments(BackpackStacks());
            mailbox.Send(toHouse, body, items);
            writing = false;
            RefreshList();
            RefreshPane();
        }

        /// <summary>Updates everything that depends on whether the player is at their mailbox.</summary>
        void UpdateReach()
        {
            var unread = mailbox.UnreadCount;
            var where = atMailbox ? "at your mailbox" : "away from your mailbox";
            window.Context = unread > 0 ? $"{unread} unread  ·  {where}" : where;

            if (takeButton != null) takeButton.SetEnabled(atMailbox);
            if (!writing && hint != null)
                hint.text = takeButton != null && !atMailbox ? "Walk to your mailbox to take the items." : "";
            UpdateSendState();
        }

        void UpdateSendState()
        {
            if (counter != null) counter.text = $"{body.Length} / {MaxBody}";
            if (sendButton == null) return;
            var items = Attachments(BackpackStacks());
            sendButton.SetEnabled(atMailbox && toHouse != 0 && items.Count <= MaxAttachments &&
                                  (body.Trim().Length > 0 || items.Count > 0));
            hint.text = items.Count > MaxAttachments ? $"At most {MaxAttachments} kinds of item per letter."
                : !atMailbox ? "Walk to your mailbox to send."
                : toHouse == 0 ? "Pick who it goes to."
                : "";
        }

        void StartWriting()
        {
            writing = true;
            toHouse = 0;
            body = "";
            attach.Clear();
        }

        List<Item> BackpackStacks()
        {
            var backpack = holdings.OfKind(ContainerKind.Backpack);
            return backpack == null ? new List<Item>() : holdings.In(backpack).ToList();
        }

        List<MailAttachment> Attachments(List<Item> stacks)
        {
            var result = new List<MailAttachment>();
            foreach (var it in stacks)
            {
                if (!attach.TryGetValue(it.Id, out var text) || !long.TryParse(text, out var q) || q <= 0) continue;
                result.Add(new MailAttachment { ItemId = it.Id, Quantity = Math.Min(q, it.Quantity) });
            }
            return result;
        }

        // ---- Small builders ----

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

        static VisualElement Actions()
        {
            var e = new VisualElement();
            e.AddToClassList("pl-actions");
            return e;
        }

        static VisualElement Dot()
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("pl-dot");
            return e;
        }

        static Button Btn(string text, Action click, bool primary = false)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("pl-btn");
            if (primary) b.AddToClassList("pl-btn--primary");
            return b;
        }

        /// <summary>The house number at the start of an address such as "3 Elm Street".</summary>
        static int HouseNumber(string address)
        {
            var space = address.IndexOf(' ');
            return space > 0 && int.TryParse(address.Substring(0, space), out var n) ? n : 0;
        }

        static string When(long ms) =>
            DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().ToString("MMM d, HH:mm");
    }
}
