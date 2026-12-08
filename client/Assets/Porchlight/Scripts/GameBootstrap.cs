using Porchlight.Client.Controls;
using Porchlight.Client.DevTools;
using Porchlight.Client.Economy;
using Porchlight.Client.House;
using Porchlight.Client.Mail;
using Porchlight.Client.Menu;
using Porchlight.Client.Networking;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Starts the game from the boot scene, which only needs this component,
    /// a camera and a light. It shows the main menu first; pressing Enter
    /// connects to the server and builds the player, UI and views in code.
    /// The neighborhood itself is a map scene that NeighborhoodView loads
    /// once the server says which map to use. <c>-skip-menu</c> on the
    /// command line goes straight into the game. With Steam running, the
    /// player is signed in with Steam and their name is their Steam name;
    /// otherwise they sign in with a development identity, named by
    /// <c>-name</c>.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] string serverUrl = "ws://127.0.0.1:7777/ws";
        [SerializeField] string playerName = "Player";
        [Tooltip("Which saved development identity to sign in as. Override with -profile on the command line.")]
        [SerializeField] string profile = "default";

        TimeOfDay timeOfDay;
        SteamSession steam;

        void Awake()
        {
            // The world keeps running when the window loses focus (glance mode later).
            Application.runInBackground = true;

            UiRoot.Create(transform); // before anything registers a window

            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            timeOfDay = gameObject.AddComponent<TimeOfDay>();
            timeOfDay.Bind(cam);
            steam = SteamSession.TryStart(gameObject);

            if (DevIdentity.HasFlag("-skip-menu"))
            {
                StartGame(cam);
                return;
            }

            // The menu is a porch at night; T does nothing until the game starts.
            timeOfDay.SetHour(22f, instant: true);
            timeOfDay.enabled = false;
            MainMenu.Show(gameObject, cam, PlayerName, steam, () =>
            {
                timeOfDay.enabled = true;
                timeOfDay.Set(TimeOfDay.Phase.Day, instant: true);
                StartGame(cam);
            });
        }

        string Profile => DevIdentity.CommandLine("-profile") ?? profile;

        // With Steam the name is the Steam name (the server looks it up
        // itself and uses this only as a fallback). Otherwise it is -name,
        // then the name the profile last picked on the old menu, then the
        // Inspector's default.
        string PlayerName => steam != null ? steam.PersonaName
            : DevIdentity.CommandLine("-name") ?? DevIdentity.SavedName(Profile) ?? playerName;

        void StartGame(Camera cam)
        {
            var url = DevIdentity.CommandLine("-server") ?? serverUrl;
            var client = gameObject.AddComponent<NeighborhoodClient>();
            client.Configure(url, PlayerName, DevIdentity.Token(Profile), steam);

            var gestures = gameObject.AddComponent<PointerGestures>();

            var neighborhood = new GameObject("Neighborhood").AddComponent<NeighborhoodView>();
            neighborhood.Bind(client);
            new GameObject("Neighbors").AddComponent<ResidentsView>().Bind(client);
            new GameObject("Shops").AddComponent<ShopsView>().Bind(client);
            var holdings = gameObject.AddComponent<Holdings>();
            holdings.Bind(client);
            var mailbox = gameObject.AddComponent<Mailbox>();
            mailbox.Bind(client);

            var player = new GameObject("Player"); // stands on the ground; movement changes only x and z
            player.transform.position = new Vector3(0f, 0f, -5f);
            var character = CharacterView.Create(player.transform);
            CharacterView.LocalPlayer = character;
            var sync = player.AddComponent<LocalPlayerSync>();
            sync.Bind(client, character.Animator);

            gameObject.AddComponent<DevConsole>();
            AdminCommands.Register(timeOfDay);

            var overhead = cam.gameObject.AddComponent<OverheadCamera>();
            overhead.Bind(player.transform, gestures);

            var mover = player.AddComponent<PlayerMover>();
            mover.Bind(overhead, character);
            var visit = gameObject.AddComponent<HouseVisit>();
            visit.Bind(client, neighborhood, player.transform, character, mover, sync, overhead);

            // On first sign-in, look at the front of the player's own house, from the street.
            void FaceHome()
            {
                neighborhood.Built -= FaceHome;
                var home = neighborhood.Home;
                if (home != null) overhead.Face(home.Marker.Heading + 180f);
            }
            neighborhood.Built += FaceHome;

            var details = gameObject.AddComponent<ItemDetailsWindow>();
            details.Bind(holdings);
            var world = gameObject.AddComponent<WorldInteraction>();
            world.Bind(cam, gestures, client, holdings, details.Show);
            var inventory = gameObject.AddComponent<InventoryWindow>();
            inventory.Bind(holdings, player.transform, world.BeginPlacing, details.Show);
            gameObject.AddComponent<ShopWindow>().Bind(holdings, player.transform);
            var wallet = gameObject.AddComponent<WalletWindow>();
            wallet.Bind(holdings, () => client.ServerNowMs);
            var mail = gameObject.AddComponent<MailWindow>();
            mail.Bind(mailbox, holdings, neighborhood, player.transform);

            var hud = gameObject.AddComponent<HudView>();
            hud.Bind(client, neighborhood, holdings, mailbox, timeOfDay, wallet.Toggle);
            hud.Rail.Add(Rail.For(inventory.Window, "box"));
            hud.Rail.Add(new RailEntry
            {
                Label = "Wallet", Icon = "coin", Theme = "wallet", Hotkey = UnityEngine.InputSystem.Key.J,
                IsOpen = () => wallet.IsOpen, Toggle = wallet.Toggle,
            });
            hud.Rail.Add(Rail.For(mail.Window, "mail", () => mailbox.UnreadCount));
            var house = gameObject.AddComponent<HouseWindow>();
            house.Bind(visit, holdings, inventory.Window);
            var houseEntry = Rail.For(house.Window, "home");
            houseEntry.Visible = () => visit.IsInside;
            hud.Rail.Add(houseEntry);
        }
    }
}
