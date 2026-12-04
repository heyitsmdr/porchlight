using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Porchlight.Protocol;

namespace Porchlight.Client.Networking
{
    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
    }

    /// <summary>
    /// One WebSocket connection to a neighborhood server. Each WebSocket message
    /// carries one binary Protobuf message. Received messages are queued so the
    /// main thread can drain them in Update; nothing here touches Unity objects.
    /// </summary>
    public sealed class ServerConnection : IDisposable
    {
        readonly ClientWebSocket socket = new ClientWebSocket();
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        readonly ConcurrentQueue<ServerMessage> inbox = new ConcurrentQueue<ServerMessage>();
        readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);

        volatile ConnectionState state = ConnectionState.Disconnected;
        volatile string lastError;

        public ConnectionState State => state;
        public string LastError => lastError;

        public bool TryReceive(out ServerMessage message) => inbox.TryDequeue(out message);

        /// <summary>Connects, sends Join, then keeps receiving in the background.</summary>
        public async Task ConnectAsync(Uri uri, string playerName)
        {
            state = ConnectionState.Connecting;
            try
            {
                await socket.ConnectAsync(uri, cts.Token).ConfigureAwait(false);
                state = ConnectionState.Connected;
                await SendAsync(new ClientMessage { Join = new Join { PlayerName = playerName } }).ConfigureAwait(false);
                _ = Task.Run(ReceiveLoop);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        /// <summary>Sends without waiting. Failures end the connection.</summary>
        public void Send(ClientMessage message)
        {
            if (state != ConnectionState.Connected) return;
            _ = SendAsync(message);
        }

        async Task SendAsync(ClientMessage message)
        {
            var data = message.ToByteArray();
            await sendLock.WaitAsync(cts.Token).ConfigureAwait(false);
            try
            {
                await socket.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, cts.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Fail(e);
            }
            finally
            {
                sendLock.Release();
            }
        }

        async Task ReceiveLoop()
        {
            var buffer = new byte[16 * 1024];
            var message = new MemoryStream();
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cts.Token)
                        .ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        Fail(null, "server closed the connection");
                        return;
                    }
                    message.Write(buffer, 0, result.Count);
                    if (!result.EndOfMessage) continue;

                    inbox.Enqueue(ServerMessage.Parser.ParseFrom(message.GetBuffer(), 0, (int)message.Length));
                    message.SetLength(0);
                }
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        void Fail(Exception e, string reason = null)
        {
            if (cts.IsCancellationRequested) return; // we closed it ourselves
            lastError = reason ?? e?.Message;
            state = ConnectionState.Disconnected;
        }

        public void Dispose()
        {
            state = ConnectionState.Disconnected;
            cts.Cancel();
            socket.Abort();
            socket.Dispose();
            cts.Dispose();
        }
    }
}
