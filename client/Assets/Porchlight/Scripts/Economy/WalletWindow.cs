using System;
using Porchlight.Protocol;
using UnityEngine;
using Rect = UnityEngine.Rect;
using UnityEngine.InputSystem;

namespace Porchlight.Client.Economy
{
    /// <summary>
    /// The wallet window (J): balance, rent, and the full journal of every
    /// coin in and out, loaded a page at a time. Placeholder IMGUI until
    /// there is real UI.
    /// </summary>
    public sealed class WalletWindow : MonoBehaviour
    {
        const int WindowId = 0x3A11;
        static readonly Color In = new Color(0.55f, 0.95f, 0.55f);
        static readonly Color Out = new Color(1f, 0.6f, 0.55f);

        Holdings holdings;
        Func<long> serverNow;
        bool open;
        Rect windowRect = new Rect(660, 200, 640, 420);
        Vector2 scroll;

        public void Bind(Holdings playerHoldings, Func<long> serverNowMs)
        {
            holdings = playerHoldings;
            serverNow = serverNowMs;
        }

        public bool IsOpen => open;

        /// <summary>Opens or closes the wallet, as J does; the rail and the coins on the HUD call this.</summary>
        public void Toggle()
        {
            open = !open;
            if (open) holdings.LoadJournal(false);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || !kb.jKey.wasPressedThisFrame || Hud.Typing) return;
            Toggle();
        }

        void OnGUI()
        {
            Hud.BeginGUI();
            if (!open || holdings?.Wallet == null) return;
            windowRect = Hud.KeepOnScreen(GUI.Window(WindowId, windowRect, Draw, "Wallet (J)"));
        }

        void Draw(int id)
        {
            var w = holdings.Wallet;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Balance: {w.Balance} coins", GUILayout.Width(150));
            GUILayout.Label(RentLine(w));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Refresh", GUILayout.Width(70))) holdings.LoadJournal(false);
            if (GUILayout.Button("Close", GUILayout.Width(60))) open = false;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("When", GUILayout.Width(120));
            GUILayout.Label("What", GUILayout.Width(170));
            GUILayout.Label("With", GUILayout.Width(160));
            GUILayout.Label("Amount", GUILayout.Width(65));
            GUILayout.Label("Balance", GUILayout.Width(65));
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var e in holdings.Journal)
            {
                GUILayout.BeginHorizontal();
                var when = DateTimeOffset.FromUnixTimeMilliseconds(e.TimeMs).ToLocalTime();
                GUILayout.Label(when.ToString("MMM d, HH:mm:ss"), GUILayout.Width(120));
                GUILayout.Label(e.Description, GUILayout.Width(170));
                GUILayout.Label(e.Counterparty, GUILayout.Width(160));
                var old = GUI.contentColor;
                GUI.contentColor = e.Amount >= 0 ? In : Out;
                GUILayout.Label(e.Amount >= 0 ? $"+{e.Amount}" : e.Amount.ToString(), GUILayout.Width(65));
                GUI.contentColor = old;
                GUILayout.Label(e.Balance.ToString(), GUILayout.Width(65));
                GUILayout.EndHorizontal();
            }
            if (holdings.JournalLoading) GUILayout.Label("Loading…");
            else if (holdings.JournalHasMore && GUILayout.Button("Load older entries")) holdings.LoadJournal(true);
            else if (!holdings.JournalHasMore) GUILayout.Label("That's everything.");
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        string RentLine(Wallet w)
        {
            var left = TimeSpan.FromMilliseconds(Math.Max(0, w.NextRentMs - serverNow()));
            var line = $"Rent {w.RentAmount} coins due in {(int)left.TotalMinutes}:{left.Seconds:00}";
            return w.RentOwed > 0 ? $"{line} · owed {w.RentOwed}" : line;
        }
    }
}
