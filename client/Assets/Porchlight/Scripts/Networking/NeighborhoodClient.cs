using System;
using System.Collections.Generic;
using Porchlight.Protocol;
using UnityEngine;
using Rect = Porchlight.Protocol.Rect;

namespace Porchlight.Client.Networking
{
    /// <summary>
    /// Keeps a connection to the neighborhood server, reconnecting when it drops,
    /// and raises events on the main thread for each message received.
    /// </summary>
    public sealed class NeighborhoodClient : MonoBehaviour
    {
        [SerializeField] string serverUrl = "ws://127.0.0.1:7777/ws";
        [SerializeField] string playerName = "Player";
        [SerializeField] float reconnectDelay = 3f;

        string devToken;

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

        public ConnectionState State => connection?.State ?? ConnectionState.Disconnected;
        public string LastError => connection?.LastError;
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

        public void Configure(string url, string name, string token)
        {
            serverUrl = url;
            playerName = name;
            devToken = token;
        }

        public void Send(ClientMessage message) => connection?.Send(message);

        void Update()
        {
            if (connection == null || connection.State == ConnectionState.Disconnected)
            {
                if (Time.unscaledTime >= nextAttempt) Connect();
                if (connection == null) return;
            }

            while (connection.TryReceive(out var message))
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
        }

        void Connect()
        {
            if (connection != null && connection.LastError != null)
                Debug.Log($"Disconnected from {serverUrl}: {connection.LastError}. Retrying.");
            connection?.Dispose();
            nextAttempt = Time.unscaledTime + reconnectDelay;
            connection = new ServerConnection();
            _ = connection.ConnectAsync(new Uri(serverUrl), new Join { PlayerName = playerName, DevToken = devToken });
        }

        void OnDestroy()
        {
            connection?.Dispose();
            connection = null;
        }
    }
}
