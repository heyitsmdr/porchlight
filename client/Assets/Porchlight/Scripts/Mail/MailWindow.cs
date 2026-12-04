using System;
using System.Collections.Generic;
using System.Linq;
using Porchlight.Client.Economy;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;
using Rect = UnityEngine.Rect;

namespace Porchlight.Client.Mail
{
    /// <summary>
    /// The mail window (M, or double-click the mailbox): letters in the
    /// mailbox on the left, the open letter or a new one on the right.
    /// Letters can be read anywhere; sending and taking attached items need
    /// the player at their mailbox, which the server checks. Also drives the
    /// player's own mailbox: its flag is up while there is unread mail, its
    /// door is open while this window is open and the player is within
    /// reach, and it is the one mailbox that can be clicked. Placeholder
    /// IMGUI until there is real UI.
    /// </summary>
    public sealed class MailWindow : MonoBehaviour
    {
        const int WindowId = 0x3A1B;
        const int MaxBody = 500;
        const int MaxAttachments = 4;

        Mailbox mailbox;
        Holdings holdings;
        NeighborhoodView neighborhood;
        Transform player;
        HouseView homeHouse;       // the player's house, whose mailbox this window drives
        Interactable homeTarget;   // makes that mailbox clickable

        bool open;
        Rect windowRect = new Rect(340, 120, 700, 440);
        Vector2 listScroll, bodyScroll, attachScroll;
        GUIStyle bold, wrap;

        long selected;     // letter being read, or 0
        bool writing;      // the right side shows a new letter
        int toHouse;       // house number the new letter goes to, or 0
        string body = "";
        readonly Dictionary<long, string> attach = new Dictionary<long, string>(); // backpack item ID to quantity text

        public void Bind(Mailbox playerMailbox, Holdings playerHoldings, NeighborhoodView neighborhoodView, Transform playerCharacter)
        {
            mailbox = playerMailbox;
            holdings = playerHoldings;
            neighborhood = neighborhoodView;
            player = playerCharacter;
            mailbox.Changed += OnChanged;
        }

        void OnDestroy()
        {
            if (mailbox != null) mailbox.Changed -= OnChanged;
        }

        void OnChanged()
        {
            if (selected != 0 && mailbox.Letter(selected) == null) selected = 0;
        }

        /// <summary>Opens the window on the list of letters.</summary>
        public void ShowLetters()
        {
            open = true;
            writing = false;
        }

        /// <summary>Opens the window on a new letter.</summary>
        public void ShowCompose()
        {
            open = true;
            StartWriting();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && !Hud.Typing) open = !open;

            BindHomeMailbox();
            if (homeHouse == null) return;
            homeHouse.SetMailFlag(mailbox != null && mailbox.UnreadCount > 0);
            // The door is open while the player is using their mail within reach of the mailbox.
            homeHouse.SetMailboxOpen(open && holdings.AtDoor(player.position));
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
            if (homeHouse != null) homeHouse.SetMailboxOpen(false);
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

        void OnGUI()
        {
            Hud.BeginGUI();
            if (!open || mailbox == null) return;
            windowRect = Hud.KeepOnScreen(GUI.Window(WindowId, windowRect, Draw, "Mail (M)"));
        }

        void Draw(int id)
        {
            bold ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            wrap ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
            var atMailbox = holdings.AtDoor(player.position);

            GUILayout.BeginHorizontal();
            GUILayout.Label(atMailbox ? "You're at your mailbox." : "Walk to your mailbox to send letters or take items out.");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Write a letter", GUILayout.Width(110))) StartWriting();
            if (GUILayout.Button("Close", GUILayout.Width(60))) open = false;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            DrawList();
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.ExpandHeight(true));
            if (writing) DrawCompose(atMailbox);
            else if (mailbox.Letter(selected) is { } letter) DrawLetter(letter, atMailbox);
            else GUILayout.Label("Pick a letter to read it.");
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        void DrawList()
        {
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(230), GUILayout.ExpandHeight(true));
            GUILayout.Label(mailbox.UnreadCount > 0 ? $"Mailbox ({mailbox.UnreadCount} unread)" : "Mailbox", bold);
            listScroll = GUILayout.BeginScrollView(listScroll);
            var any = false;
            foreach (var l in mailbox.Letters)
            {
                any = true;
                var label = $"{(l.Read ? "" : "[new] ")}{l.FromName}{(l.Items.Count > 0 ? " (items)" : "")}\n{When(l.DeliveredAtMs)}";
                var old = GUI.color;
                if (l.Id == selected && !writing) GUI.color = new Color(0.7f, 0.85f, 1f);
                if (GUILayout.Button(label, GUILayout.Height(38)))
                {
                    selected = l.Id;
                    writing = false;
                    bodyScroll = Vector2.zero;
                    mailbox.Open(l.Id);
                }
                GUI.color = old;
            }
            if (!any) GUILayout.Label("No mail.");
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        void DrawLetter(Letter l, bool atMailbox)
        {
            GUILayout.Label(string.IsNullOrEmpty(l.FromAddress) ? $"From {l.FromName}" : $"From {l.FromName}, {l.FromAddress}", bold);
            GUILayout.Label($"Arrived {When(l.DeliveredAtMs)}");
            bodyScroll = GUILayout.BeginScrollView(bodyScroll, GUILayout.ExpandHeight(true));
            GUILayout.Label(string.IsNullOrEmpty(l.Body) ? "(no message)" : l.Body, wrap);
            GUILayout.EndScrollView();

            if (l.Items.Count > 0)
            {
                GUILayout.Label("Enclosed: " + string.Join(", ", l.Items.Select(it => $"{holdings.Type(it.TypeId).Name} × {it.Quantity}")));
                GUI.enabled = atMailbox;
                if (GUILayout.Button(atMailbox ? "Take items into your backpack" : "Take items (at your mailbox)")) mailbox.TakeItems(l.Id);
                GUI.enabled = true;
            }

            GUILayout.BeginHorizontal();
            if (!string.IsNullOrEmpty(l.FromAddress) && GUILayout.Button("Reply", GUILayout.Width(80)))
            {
                StartWriting();
                toHouse = HouseNumber(l.FromAddress);
            }
            GUILayout.FlexibleSpace();
            GUI.enabled = l.Items.Count == 0;
            if (GUILayout.Button(new GUIContent("Throw away", l.Items.Count > 0 ? "Take the items out first" : ""), GUILayout.Width(90)))
                mailbox.Delete(l.Id);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        void DrawCompose(bool atMailbox)
        {
            GUILayout.Label("To:", bold);
            var neighbors = neighborhood.Plots
                .Where(p => !string.IsNullOrEmpty(p.OwnerId) && !p.IsHome)
                .OrderBy(p => p.HouseNumber).ToList();
            if (neighbors.Count == 0) GUILayout.Label("Nobody else lives on your street yet.");
            GUILayout.BeginHorizontal();
            var column = 0;
            foreach (var p in neighbors)
            {
                if (column++ == 3)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    column = 1;
                }
                var chosen = GUILayout.Toggle(toHouse == p.HouseNumber, $"{p.HouseNumber}: {p.OwnerName}", GUI.skin.button, GUILayout.Width(140));
                if (chosen) toHouse = p.HouseNumber;
            }
            GUILayout.EndHorizontal();

            GUILayout.Label($"Message ({body.Length}/{MaxBody}):", bold);
            body = GUILayout.TextArea(body, MaxBody, GUILayout.Height(90));

            GUILayout.Label("Enclose from your backpack (how many of each):", bold);
            var backpack = holdings.OfKind(ContainerKind.Backpack);
            attachScroll = GUILayout.BeginScrollView(attachScroll, GUILayout.Height(80));
            var stacks = backpack == null ? new List<Item>() : holdings.In(backpack).ToList();
            if (stacks.Count == 0) GUILayout.Label("Your backpack is empty.");
            foreach (var it in stacks)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{holdings.Type(it.TypeId).Name} (have {it.Quantity})", GUILayout.Width(200));
                attach.TryGetValue(it.Id, out var text);
                attach[it.Id] = GUILayout.TextField(text ?? "", 7, GUILayout.Width(50));
                if (GUILayout.Button("All", GUILayout.Width(40))) attach[it.Id] = it.Quantity.ToString();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            var items = Attachments(stacks);
            GUILayout.BeginHorizontal();
            if (items.Count > MaxAttachments) GUILayout.Label($"At most {MaxAttachments} kinds of item per letter.");
            else if (!atMailbox) GUILayout.Label("Walk to your mailbox to send.");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cancel", GUILayout.Width(70))) writing = false;
            GUI.enabled = atMailbox && toHouse != 0 && items.Count <= MaxAttachments &&
                          (body.Trim().Length > 0 || items.Count > 0);
            if (GUILayout.Button("Send", GUILayout.Width(70)))
            {
                mailbox.Send(toHouse, body, items);
                writing = false;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        void StartWriting()
        {
            writing = true;
            toHouse = 0;
            body = "";
            attach.Clear();
        }

        List<MailAttachment> Attachments(List<Item> stacks)
        {
            var list = new List<MailAttachment>();
            foreach (var it in stacks)
            {
                if (!attach.TryGetValue(it.Id, out var text) || !long.TryParse(text, out var q) || q <= 0) continue;
                list.Add(new MailAttachment { ItemId = it.Id, Quantity = Math.Min(q, it.Quantity) });
            }
            return list;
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
