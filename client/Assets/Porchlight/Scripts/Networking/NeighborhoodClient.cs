using System;
using System.Collections.Generic;
using Porchlight.Protocol;
using UnityEngine;
using Rect = Porchlight.Protocol.Rect;

namespace Porchlight.Client.Networking
{
    /// <summary>
    /// Keeps a connection to the neighborhood server, reconnecting when it drops,
    /// and raises events on the main thread for each message received. It signs
    /// in with a fresh Steam ticket on every attempt when it has a
    /// <see cref="SteamSession"/>, and with the development token otherwise.
    /// </summary>
    public sealed class NeighborhoodClient : MonoBehaviour
    {
        [SerializeField] string serverUrl = "ws://127.0.0.1:7777/ws";
        [SerializeField] string playerName = "Player";
        [SerializeField] float reconnectDelay = 3f;

        string devToken;
        SteamSession steam;
        bool waitingForTicket;
        string ticketError;
        bool holding;
        readonly Queue<ServerMessage> held = new Queue<ServerMessage>();

        ServerConnection connection;
        float nextAttempt;
        long clockOffsetMs;

        public event Action<Welcome> WelcomeReceived;
        public event Action<TileUpdate> TileUpdated;
        public event Action<PlotUpdate> PlotUpdated;
        public event Action<Player> PlayerJoined;
        public event Action<string> PlayerLeft;
        public event Action<PlayerMoved> PlayerMoved;
        public event Action<PlayerEmoted> PlayerEmoted;
        public event Action<PlayerInside> PlayerInside;
        public event Action<string> ErrorReceived;
        public event Action<InventoryUpdate> InventoryUpdated;
        public event Action<WalletUpdate> WalletUpdated;
        public event Action<WalletJournal> WalletJournalReceived;
        public event Action<string> NoticeReceived;
        public event Action<MailUpdate> MailUpdated;

        /// <summary>Raised while holding, when the server accepts sign-in (its Welcome arrives).</summary>
        public event Action SignedIn;

        public ConnectionState State => connection?.State ?? ConnectionState.Disconnected;
        public string LastError => connection?.LastError ?? ticketError;
        public string ServerUrl => serverUrl;
        public string PlayerName => playerName;

        /// <summary>The signed-in player's account ID, from the last Welcome.</summary>
        public string PlayerId { get; private set; }

        /// <summary>The plot the player lives on, from the last Welcome.</summary>
        public int HomePlotId { get; private set; }

        /// <summary>The area players can walk in, from the last Welcome.</summary>
        public Rect Bounds { get; private set; }

        /// <summary>Everything solid on the ground, from the last Welcome or ObstacleUpdate.</summary>
        public IReadOnlyList<Obstacle> Obstacles { get; private set; } = Array.Empty<Obstacle>();

        /// <summary>How far a character's centre keeps from an obstacle, from the last Welcome.</summary>
        public float CharacterRadius { get; private set; }

        /// <summary>The server's clock, estimated from the last Welcome.</summary>
        public long ServerNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + clockOffsetMs;

        /// <summary>
        /// Sets where to connect and how to sign in: with <paramref name="steamSession"/>
        /// if there is one (the server then uses the Steam name), else with
        /// <paramref name="token"/>.
        /// </summary>
        public void Configure(string url, string name, string token, SteamSession steamSession = null)
        {
            serverUrl = url;
            playerName = name;
            devToken = token;
            steam = steamSession;
        }

        /// <summary>Whether this client signs in with Steam.</summary>
        public bool UsesSteam => steam != null;

        public void Send(ClientMessage message) => connection?.Send(message);

        /// <summary>
        /// Holds back what the server sends, apart from errors, until
        /// <see cref="Release"/>, so the main menu can wait for sign-in
        /// before the views exist. <see cref="SignedIn"/> still fires when
        /// the Welcome arrives. Set before the first Update.
        /// </summary>
        public void HoldUntilReleased() => holding = true;

        /// <summary>Delivers everything held back, in order, and stops holding.</summary>
        public void Release()
        {
            holding = false;
            while (held.Count > 0) Dispatch(held.Dequeue());
        }

        void Update()
        {
            if (connection == null || connection.State == ConnectionState.Disconnected)
            {
                if (Time.unscaledTime >= nextAttempt) Connect();
                if (connection == null) return;
            }

            while (connection.TryReceive(out var message))
            {
                if (holding) Hold(message);
                else Dispatch(message);
            }
        }

        // While holding, sign-in's outcome is reported straight away and
        // everything else waits for Release.
        void Hold(ServerMessage message)
        {
            switch (message.MsgCase)
            {
                case ServerMessage.MsgOneofCase.Error:
                    Debug.LogWarning($"Server: {message.Error.Message}");
                    ErrorReceived?.Invoke(message.Error.Message);
                    return;
                case ServerMessage.MsgOneofCase.Welcome:
                    held.Clear(); // a reconnect starts over
                    held.Enqueue(message);
                    SignedIn?.Invoke();
                    return;
                default:
                    held.Enqueue(message);
                    return;
            }
        }

        void Dispatch(ServerMessage message)
        {
            switch (message.MsgCase)
            {
                case ServerMessage.MsgOneofCase.Welcome:
                    clockOffsetMs = message.Welcome.ServerTimeMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    PlayerId = message.Welcome.PlayerId;
                    HomePlotId = message.Welcome.HomePlotId;
                    Bounds = message.Welcome.Bounds;
                    Obstacles = message.Welcome.Obstacles;
                    CharacterRadius = message.Welcome.CharacterRadius;
                    // The server's copy of the name wins: it cleans it, and
                    // with Steam it is the Steam name.
                    foreach (var p in message.Welcome.Players)
                        if (p.Id == PlayerId && !string.IsNullOrEmpty(p.Name)) playerName = p.Name;
                    WelcomeReceived?.Invoke(message.Welcome);
                    break;
                case ServerMessage.MsgOneofCase.ObstacleUpdate:
                    Obstacles = message.ObstacleUpdate.Obstacles;
                    break;
                case ServerMessage.MsgOneofCase.TileUpdate:
                    TileUpdated?.Invoke(message.TileUpdate);
                    break;
                case ServerMessage.MsgOneofCase.PlotUpdate:
                    PlotUpdated?.Invoke(message.PlotUpdate);
                    break;
                case ServerMessage.MsgOneofCase.PlayerJoined:
                    PlayerJoined?.Invoke(message.PlayerJoined.Player);
                    break;
                case ServerMessage.MsgOneofCase.PlayerLeft:
                    PlayerLeft?.Invoke(message.PlayerLeft.PlayerId);
                    break;
                case ServerMessage.MsgOneofCase.PlayerMoved:
                    PlayerMoved?.Invoke(message.PlayerMoved);
                    break;
                case ServerMessage.MsgOneofCase.PlayerEmoted:
                    PlayerEmoted?.Invoke(message.PlayerEmoted);
                    break;
                case ServerMessage.MsgOneofCase.PlayerInside:
                    PlayerInside?.Invoke(message.PlayerInside);
                    break;
                case ServerMessage.MsgOneofCase.InventoryUpdate:
                    InventoryUpdated?.Invoke(message.InventoryUpdate);
                    break;
                case ServerMessage.MsgOneofCase.WalletUpdate:
                    WalletUpdated?.Invoke(message.WalletUpdate);
                    break;
                case ServerMessage.MsgOneofCase.WalletJournal:
                    WalletJournalReceived?.Invoke(message.WalletJournal);
                    break;
                case ServerMessage.MsgOneofCase.MailUpdate:
                    MailUpdated?.Invoke(message.MailUpdate);
                    break;
                case ServerMessage.MsgOneofCase.Notice:
                    NoticeReceived?.Invoke(message.Notice.Message);
                    break;
                case ServerMessage.MsgOneofCase.Error:
                    Debug.LogWarning($"Server: {message.Error.Message}");
                    ErrorReceived?.Invoke(message.Error.Message);
                    break;
            }
        }

        void Connect()
        {
            if (connection != null && connection.LastError != null)
                Debug.Log($"Disconnected from {serverUrl}: {connection.LastError}. Retrying.");
            connection?.Dispose();
            connection = null;
            nextAttempt = Time.unscaledTime + reconnectDelay;
            if (steam == null)
            {
                Open(new Join { PlayerName = playerName, DevToken = devToken });
                return;
            }

            // Steam answers on a later frame; until then there is no connection.
            if (waitingForTicket) return;
            waitingForTicket = true;
            steam.RequestTicket(ticket =>
            {
                waitingForTicket = false;
                if (this == null) return;
                if (ticket == null)
                {
                    ticketError = "Steam didn't give a sign-in ticket";
                    return;
                }
                ticketError = null;
                Open(new Join { PlayerName = playerName, SteamTicket = ticket });
            });
        }

        void Open(Join join)
        {
            connection = new ServerConnection();
            _ = connection.ConnectAsync(new Uri(serverUrl), join);
        }

        void OnDestroy()
        {
            connection?.Dispose();
            connection = null;
        }
    }
}
