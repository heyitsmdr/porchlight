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
using UnityEngine.Serialization;

namespace Porchlight.Client
{
    /// <summary>
    /// Starts the game from the boot scene, which only needs this component,
    /// a camera and a light. It shows the main menu first; pressing Enter
    /// connects to the server and signs in while the menu stays up, holding
    /// back the server's messages. Once the server accepts, the menu fades
    /// out, and this builds the player, UI and views in code, then lets the
    /// held messages through; the menu's dark lifts when the neighborhood is
    /// built.
    /// The neighborhood itself is a map scene that NeighborhoodView loads
    /// once the server says which map to use. <c>-skip-menu</c> on the
    /// command line goes straight into the game. With Steam running, the
    /// player is signed in with Steam and their name is their Steam name;
    /// otherwise they sign in with a development identity, named by
    /// <c>-name</c>.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Tooltip("The server for development: the Editor, Development Builds, and builds run with -local or -dev.")]
        [FormerlySerializedAs("serverUrl")]
        [SerializeField] string localServerUrl = "ws://127.0.0.1:7777/ws";
        [Tooltip("The hosted server, for release builds such as the Steam build.")]
        [SerializeField] string publicServerUrl = "wss://146-190-147-198.sslip.io/ws";
        [SerializeField] string playerName = "Player";
        [Tooltip("Which saved development identity to sign in as. Override with -profile on the command line.")]
        [SerializeField] string profile = "default";

        TimeOfDay timeOfDay;
        SteamSession steam;
        MainMenu menu;
        NeighborhoodClient client;   // while signing in from the menu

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
                StartGame(cam, CreateClient());
                return;
            }

            // The menu is a porch at night; T does nothing until the game starts.
            timeOfDay.SetHour(22f, instant: true);
            timeOfDay.enabled = false;
            menu = MainMenu.Show(gameObject, cam, PlayerName, steam, SignIn, () =>
            {
                timeOfDay.enabled = true;
                timeOfDay.Set(TimeOfDay.Phase.Day, instant: true);
                var neighborhood = StartGame(cam, client);
                void Ready()
                {
                    neighborhood.Built -= Ready;
                    menu.WorldReady();
                }
                neighborhood.Built += Ready;
                client.Release();
            });
        }

        // Enter on the menu: connect and sign in, holding the server's
        // messages until the game is built. A refusal goes back to the menu.
        void SignIn()
        {
            if (client != null) Destroy(client);
            client = CreateClient();
            client.HoldUntilReleased();
            client.SignedIn += OnSignedIn;
            client.ErrorReceived += OnSignInRefused;
            StartCoroutine(ReportSignIn(client));
        }

        void OnSignedIn()
        {
            client.SignedIn -= OnSignedIn;
            client.ErrorReceived -= OnSignInRefused;
            menu.SignedIn();
        }

        void OnSignInRefused(string message)
        {
            client.SignedIn -= OnSignedIn;
            client.ErrorReceived -= OnSignInRefused;
            Destroy(client); // stops it reconnecting
            client = null;
            menu.SignInFailed(message);
        }

        // While waiting, say so if the server can't be reached; the client
        // keeps retrying.
        System.Collections.IEnumerator ReportSignIn(NeighborhoodClient signingIn)
        {
            var wait = new WaitForSecondsRealtime(0.25f);
            while (signingIn != null && signingIn == client && menu != null && !menu.HasSignedIn)
            {
                var down = signingIn.State == ConnectionState.Disconnected && signingIn.LastError != null;
                menu.SetStatus(down ? "Can't reach the server yet. Still trying..." : null);
                yield return wait;
            }
        }

        string Profile => DevIdentity.CommandLine("-profile") ?? profile;

        // With Steam the name is the Steam name (the server looks it up
        // itself and uses this only as a fallback). Otherwise it is -name,
        // then the name the profile last picked on the old menu, then the
        // Inspector's default.
        string PlayerName => steam != null ? steam.PersonaName
            : DevIdentity.CommandLine("-name") ?? DevIdentity.SavedName(Profile) ?? playerName;

        NeighborhoodClient CreateClient()
        {
            var created = gameObject.AddComponent<NeighborhoodClient>();
            created.Configure(ServerUrl, PlayerName, DevIdentity.Token(Profile), steam);
            return created;
        }

        // -server wins. Otherwise development (the Editor, a Development
        // Build, -local, or -dev, since the public server turns development
        // sign-in off) uses the local server, and a release build such as
        // the Steam build uses the public one.
        string ServerUrl
        {
            get
            {
                var url = DevIdentity.CommandLine("-server");
                if (url != null) return url;
                var local = Application.isEditor || Debug.isDebugBuild
                    || DevIdentity.HasFlag("-local") || DevIdentity.HasFlag("-dev");
                return local ? localServerUrl : publicServerUrl;
            }
        }

        // Builds the player, UI and views around a client; returns the
        // neighborhood view, whose Built says when the map is up.
        NeighborhoodView StartGame(Camera cam, NeighborhoodClient client)
        {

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
            houseEntry.Visible = () => visit.IsInsideHouse;
            hud.Rail.Add(houseEntry);
            var postOffice = gameObject.AddComponent<PostOfficeWindow>();
            postOffice.Bind(visit);
            var postOfficeEntry = Rail.For(postOffice.Window, "town");
            postOfficeEntry.Visible = () => postOffice.Inside;
            hud.Rail.Add(postOfficeEntry);
            return neighborhood;
        }
    }
}
