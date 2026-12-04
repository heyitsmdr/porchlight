using Porchlight.Client.Networking;
using UnityEngine;

namespace Porchlight.Client
{
    /// <summary>
    /// Placeholder HUD: connection state, the last server error, and controls.
    /// </summary>
    public sealed class StatusOverlay : MonoBehaviour
    {
        const float ErrorSeconds = 4f;

        [SerializeField] NeighborhoodClient client;

        string error;
        float errorUntil;

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.ErrorReceived += OnError;
        }

        void OnDestroy()
        {
            if (client != null) client.ErrorReceived -= OnError;
        }

        void OnError(string message)
        {
            error = message;
            errorUntil = Time.unscaledTime + ErrorSeconds;
        }

        void OnGUI()
        {
            if (client == null) return;
            GUILayout.BeginArea(new Rect(10, 10, 420, 140), GUI.skin.box);
            var state = client.State == ConnectionState.Disconnected && client.LastError != null
                ? $"Disconnected ({client.LastError}), retrying"
                : client.State.ToString();
            GUILayout.Label($"Server {client.ServerUrl}: {state}");
            GUILayout.Label("WASD move · hold right mouse to turn the camera · scroll to zoom");
            GUILayout.Label("Right-click a tile for actions · double-click to plant or harvest");
            if (error != null && Time.unscaledTime < errorUntil) GUILayout.Label($"Server: {error}");
            GUILayout.EndArea();
        }
    }
}
