using Porchlight.Client.Controls;
using Porchlight.Client.DevTools;
using Porchlight.Client.Economy;
using Porchlight.Client.Mail;
using Porchlight.Client.Networking;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Starts the game from the boot scene, which only needs this component,
    /// a camera and a light. It connects to the server and builds the
    /// player, UI and views in code. The neighborhood itself is a map scene
    /// that NeighborhoodView loads once the server says which map to use.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] string serverUrl = "ws://127.0.0.1:7777/ws";
        [SerializeField] string playerName = "Player";
        [Tooltip("Which saved development identity to sign in as. Override with -profile on the command line.")]
        [SerializeField] string profile = "default";

        void Awake()
        {
            // The world keeps running when the window loses focus (glance mode later).
            Application.runInBackground = true;

            var url = DevIdentity.CommandLine("-server") ?? serverUrl;
            var who = DevIdentity.CommandLine("-profile") ?? profile;
            var name = DevIdentity.CommandLine("-name") ?? playerName;
            var client = gameObject.AddComponent<NeighborhoodClient>();
            client.Configure(url, name, DevIdentity.Token(who));

            UiRoot.Create(transform); // before anything registers a window
            var gestures = gameObject.AddComponent<PointerGestures>();

            var neighborhood = new GameObject("Neighborhood").AddComponent<NeighborhoodView>();
            neighborhood.Bind(client);
            new GameObject("Neighbors").AddComponent<ResidentsView>().Bind(client);
            new GameObject("Shops").AddComponent<ShopsView>().Bind(client);
            var holdings = gameObject.AddComponent<Holdings>();
            holdings.Bind(client);
            var mailbox = gameObject.AddComponent<Mailbox>();
            mailbox.Bind(client);

            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "Player";
            Destroy(player.GetComponent<Collider>()); // don't block clicks on tiles
            player.transform.position = new Vector3(0f, 1f, -5f);
            player.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
            SetColor(player, new Color(0.95f, 0.8f, 0.45f));
            Shapes.Box(player.transform, "Nose", new Vector3(0f, 0.3f, 0.5f), new Vector3(0.25f, 0.17f, 0.33f),
                new Color(0.75f, 0.6f, 0.3f));
            player.AddComponent<LocalPlayerSync>().Bind(client);

            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            gameObject.AddComponent<BackdropBlur>().Bind(cam);
            var timeOfDay = gameObject.AddComponent<TimeOfDay>();
            timeOfDay.Bind(cam);
            gameObject.AddComponent<DevConsole>();
            AdminCommands.Register(timeOfDay);

            var overhead = cam.gameObject.AddComponent<OverheadCamera>();
            overhead.Bind(player.transform, gestures);

            player.AddComponent<PlayerMover>().Bind(overhead);

            // On first sign-in, look at the front of the player's own house, from the street.
            void FaceHome()
            {
                neighborhood.Built -= FaceHome;
                var home = neighborhood.Home;
                if (home != null) overhead.Face(home.Marker.Heading + 180f);
            }
            neighborhood.Built += FaceHome;

            gameObject.AddComponent<WorldInteraction>().Bind(cam, gestures, client, holdings);
            var inventory = gameObject.AddComponent<InventoryWindow>();
            inventory.Bind(holdings, player.transform);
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
                Label = "Wallet", Icon = "coin", Hotkey = UnityEngine.InputSystem.Key.J,
                IsOpen = () => wallet.IsOpen, Toggle = wallet.Toggle,
            });
            hud.Rail.Add(Rail.For(mail.Window, "mail", () => mailbox.UnreadCount));
        }

        static void SetColor(GameObject go, Color color)
        {
            var r = go.GetComponent<Renderer>();
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            r.SetPropertyBlock(block);
        }
    }
}
