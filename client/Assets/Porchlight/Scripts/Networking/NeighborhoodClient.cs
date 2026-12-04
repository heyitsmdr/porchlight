using System;
using Porchlight.Protocol;
using UnityEngine;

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

        ServerConnection connection;
        float nextAttempt;
        long clockOffsetMs;

        public event Action<Welcome> WelcomeReceived;
        public event Action<TileUpdate> TileUpdated;
        public event Action<string> ErrorReceived;

        public ConnectionState State => connection?.State ?? ConnectionState.Disconnected;
        public string LastError => connection?.LastError;
        public string ServerUrl => serverUrl;

        /// <summary>The server's clock, estimated from the last Welcome.</summary>
        public long ServerNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + clockOffsetMs;

        public void Configure(string url, string name)
        {
            serverUrl = url;
            playerName = name;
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
                        WelcomeReceived?.Invoke(message.Welcome);
                        break;
                    case ServerMessage.MsgOneofCase.TileUpdate:
                        TileUpdated?.Invoke(message.TileUpdate);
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
            _ = connection.ConnectAsync(new Uri(serverUrl), playerName);
        }

        void OnDestroy()
        {
            connection?.Dispose();
            connection = null;
        }
    }
}
