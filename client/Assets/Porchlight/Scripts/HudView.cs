using System;
using Porchlight.Client.Economy;
using Porchlight.Client.Mail;
using Porchlight.Client.Networking;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using UnityEngine;
using UnityEngine.UIElements;
using Label = UnityEngine.UIElements.Label;

namespace Porchlight.Client
{
    /// <summary>
    /// The pieces always on screen: the rail down the left edge, your
    /// address top left, the time, coins and rent top right, a line while
    /// the server is unreachable, toasts for notices and errors, and a
    /// controls hint. It only shows state; buttons open windows.
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        const float ErrorSeconds = 5f;
        const float NoticeSeconds = 10f;

        NeighborhoodClient client;
        NeighborhoodView neighborhood;
        Holdings holdings;
        Mailbox mailbox;
        TimeOfDay timeOfDay;
        Action toggleWallet;

        VisualElement root;
        Label address, breadcrumb, time, timeSub, coins, rent, connection, toastTitle, toastText;
        VisualElement toast;
        float toastUntil;

        public Rail Rail { get; private set; }

        public void Bind(NeighborhoodClient neighborhoodClient, NeighborhoodView neighborhoodView, Holdings playerHoldings,
            Mailbox playerMailbox, TimeOfDay clock, Action walletToggle)
        {
            client = neighborhoodClient;
            neighborhood = neighborhoodView;
            holdings = playerHoldings;
            mailbox = playerMailbox;
            timeOfDay = clock;
            toggleWallet = walletToggle;
            Build();
            client.ErrorReceived += OnError;
            client.NoticeReceived += OnNotice;
            mailbox.Arrived += OnMailArrived;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.ErrorReceived -= OnError;
            client.NoticeReceived -= OnNotice;
            mailbox.Arrived -= OnMailArrived;
        }

        void Build()
        {
            root = UiRoot.HudLayer;

            Rail = new Rail();
            root.Add(Rail);
            root.Add(Rail.Tip);
            WindowManager.LeftInset = Rail.Inset;

            // Top left: where you live.
            var place = Pill("home", "pl-pill__icon--home");
            place.AddToClassList("pl-hud-place");
            var text = Box("");
            text.pickingMode = PickingMode.Ignore;
            address = Text("", "pl-hud-place__address");
            breadcrumb = Text("", "pl-hud-place__crumb");
            address.pickingMode = breadcrumb.pickingMode = PickingMode.Ignore;
            text.Add(address);
            text.Add(breadcrumb);
            place.Add(text);
            place.pickingMode = PickingMode.Ignore;
            root.Add(place);

            // Top right: time, then coins and rent (click for the wallet).
            var bar = Box("pl-hud-bar");
            bar.pickingMode = PickingMode.Ignore;
            var clock = Pill("clock", "pl-pill__icon--time");
            var clockText = Box("");
            time = Text("", "pl-hud-bar__big");
            timeSub = Text("", "pl-hud-bar__sub");
            clockText.Add(time);
            clockText.Add(timeSub);
            clock.Add(clockText);
            bar.Add(clock);
            var money = Pill("coin", "pl-pill__icon--coins");
            money.AddToClassList("pl-pill--button");
            money.tooltip = "Wallet (J)";
            var moneyText = Box("");
            moneyText.pickingMode = PickingMode.Ignore;
            coins = Text("", "pl-hud-bar__big");
            rent = Text("", "pl-hud-bar__sub");
            moneyText.Add(coins);
            moneyText.Add(rent);
            money.Add(moneyText);
            money.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                toggleWallet?.Invoke();
                e.StopPropagation();
            });
            bar.Add(money);
            root.Add(bar);

            // Top centre, only while the server can't be reached.
            connection = Text("", "pl-hud-connection");
            connection.pickingMode = PickingMode.Ignore;
            root.Add(connection);

            // Bottom right: the latest notice or error.
            toast = Box("pl-toast");
            var toastBody = Box("pl-grow");
            toastTitle = Text("", "pl-toast__title");
            toastText = Text("", "pl-toast__text");
            toastBody.Add(toastTitle);
            toastBody.Add(toastText);
            toast.Add(toastBody);
            var dismiss = new Button(() => toastUntil = 0f) { text = "×" };
            dismiss.AddToClassList("pl-icon-btn");
            toast.Add(dismiss);
            root.Add(toast);

            var hint = Text("WASD move  ·  hold right mouse to turn  ·  scroll to zoom  ·  right-click a tile for actions  ·  double-click to plant or harvest",
                "pl-hud-hint");
            hint.pickingMode = PickingMode.Ignore;
            root.Add(hint);
        }

        void Update()
        {
            if (root == null) return;
            Rail.Refresh();

            var connected = client.State == ConnectionState.Connected;
            var down = client.State == ConnectionState.Disconnected && client.LastError != null
                ? "Can't reach the server, retrying"
                : $"{client.State} to the server…";
            connection.text = down;
            connection.style.display = connected ? DisplayStyle.None : DisplayStyle.Flex;

            var home = neighborhood != null ? neighborhood.Home : null;
            address.text = home != null ? home.Address : client.PlayerName;
            var online = neighborhood != null ? neighborhood.OnlineCount : 0;
            breadcrumb.text = connected && home != null
                ? $"{client.PlayerName}  ·  {home.StreetName}  ·  {online} online"
                : "Not signed in";

            time.text = timeOfDay.Hour.HasValue
                ? $"{timeOfDay.Describe()}  {timeOfDay.Current.ToString().ToUpperInvariant()}"
                : timeOfDay.Current.ToString().ToUpperInvariant();
            timeSub.text = "T to change";

            var w = holdings.Wallet;
            if (connected && w != null)
            {
                coins.text = $"{w.Balance:N0} coins";
                var left = TimeSpan.FromMilliseconds(Math.Max(0, w.NextRentMs - client.ServerNowMs));
                rent.text = w.RentOwed > 0
                    ? $"rent {w.RentAmount} in {(int)left.TotalMinutes}:{left.Seconds:00}  ·  {w.RentOwed:N0} overdue"
                    : $"rent {w.RentAmount} in {(int)left.TotalMinutes}:{left.Seconds:00}";
                rent.EnableInClassList("pl-strain", w.RentOwed > 0);
            }
            else
            {
                coins.text = "— coins";
                rent.text = "";
            }

            toast.style.display = Time.unscaledTime < toastUntil ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void OnMailArrived(Protocol.Letter letter) =>
            Toast($"Mail from {letter.FromName}", "Press M to read it.", false, NoticeSeconds);

        void OnNotice(string message) => Toast("Notice", message, false, NoticeSeconds);

        void OnError(string message) => Toast("Couldn't do that", message, true, ErrorSeconds);

        void Toast(string title, string message, bool error, float seconds)
        {
            toastTitle.text = title;
            toastText.text = message;
            toast.EnableInClassList("pl-toast--error", error);
            toastUntil = Time.unscaledTime + seconds;
        }

        /// <summary>A white HUD pill starting with a round coloured icon.</summary>
        static VisualElement Pill(string icon, string iconClass)
        {
            var pill = Box("pl-pill");
            var tile = Box("pl-pill__icon");
            tile.AddToClassList(iconClass);
            tile.pickingMode = PickingMode.Ignore;
            tile.Add(new Icon(icon, 22f, 2.4f));
            pill.Add(tile);
            return pill;
        }

        static VisualElement Box(string cls)
        {
            var e = new VisualElement();
            if (!string.IsNullOrEmpty(cls)) e.AddToClassList(cls);
            return e;
        }

        static Label Text(string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            return l;
        }
    }
}
