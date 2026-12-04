using Porchlight.Client.Economy;
using Porchlight.Client.Networking;
using Porchlight.Client.World;
using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Placeholder HUD: connection state, coins and rent, the last server
    /// error or notice, and controls.
    /// </summary>
    public sealed class StatusOverlay : MonoBehaviour
    {
        const float ErrorSeconds = 4f;
        const float NoticeSeconds = 10f;

        [SerializeField] NeighborhoodClient client;
        [SerializeField] NeighborhoodView neighborhood;

        Holdings holdings;
        string error;
        float errorUntil;
        string notice;
        float noticeUntil;

        public void Bind(NeighborhoodClient neighborhoodClient, NeighborhoodView neighborhoodView, Holdings playerHoldings)
        {
            client = neighborhoodClient;
            neighborhood = neighborhoodView;
            holdings = playerHoldings;
            client.ErrorReceived += OnError;
            client.NoticeReceived += OnNotice;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.ErrorReceived -= OnError;
            client.NoticeReceived -= OnNotice;
        }

        void OnNotice(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        void OnError(string message)
        {
            error = message;
            errorUntil = Time.unscaledTime + ErrorSeconds;
        }

        void OnGUI()
        {
            if (client == null) return;
            GUILayout.BeginArea(new Rect(10, 10, 520, 185), GUI.skin.box);
            var state = client.State == ConnectionState.Disconnected && client.LastError != null
                ? $"Disconnected ({client.LastError}), retrying"
                : client.State.ToString();
            GUILayout.Label($"Server {client.ServerUrl}: {state}");
            if (client.State == ConnectionState.Connected && client.HomePlotId != 0)
                GUILayout.Label($"Signed in as {client.PlayerName}, living at {neighborhood?.Home?.Address}. {neighborhood?.OnlineCount} online.");
            var w = holdings?.Wallet;
            if (client.State == ConnectionState.Connected && w != null)
            {
                var left = System.TimeSpan.FromMilliseconds(System.Math.Max(0, w.NextRentMs - client.ServerNowMs));
                var owed = w.RentOwed > 0 ? $" · {w.RentOwed} overdue" : "";
                GUILayout.Label($"{w.Balance} coins · rent {w.RentAmount} due in {(int)left.TotalMinutes}:{left.Seconds:00}{owed} · " +
                                $"{holdings.Count(Protocol.ContainerKind.Backpack, "tomato_seed")} seeds, " +
                                $"{holdings.Count(Protocol.ContainerKind.Backpack, "tomato")} tomatoes in your backpack");
            }
            GUILayout.Label("WASD move · hold right mouse to turn the camera · scroll to zoom · I inventory · J wallet");
            GUILayout.Label("Right-click a tile for actions · double-click to plant or harvest");
            if (error != null && Time.unscaledTime < errorUntil) GUILayout.Label($"Server: {error}");
            else if (notice != null && Time.unscaledTime < noticeUntil) GUILayout.Label(notice);
            GUILayout.EndArea();
        }
    }
}
