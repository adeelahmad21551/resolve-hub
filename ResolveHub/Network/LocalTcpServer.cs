using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ResolveHub.Config;

namespace ResolveHub.Network
{

    public record TcpRequest(string Action, JsonElement? Payload);

    public record TcpResponse(bool Success, string Message, JsonElement? Data = null);

    public sealed class LocalTcpServer : IDisposable
    {
        private TcpListener?          _listener;
        private CancellationTokenSource _cts = new();
        private bool                  _disposed;

        public event Action<string>? OnRequestReceived;
        public event Action<string>? OnLogMessage;

        public void Start()
        {
            if (_listener is not null) return;

            var endpoint = new IPEndPoint(IPAddress.Loopback, AppSettings.TcpPort);
            _listener    = new TcpListener(endpoint);
            _listener.Start();

            Log($"TCP server started on {AppSettings.TcpHost}:{AppSettings.TcpPort}");

            Task.Run(AcceptLoopAsync, _cts.Token);
        }

        public void Stop()
        {
            _cts.Cancel();
            _listener?.Stop();
            _listener = null;
            Log("TCP server stopped.");
        }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    TcpClient client = await _listener!.AcceptTcpClientAsync(_cts.Token);

                    _ = Task.Run(() => HandleClientAsync(client), _cts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log($"Accept error: {ex.Message}");
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            string remoteEp = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
            Log($"Client connected: {remoteEp}");

            try
            {
                await using NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
                    { AutoFlush = true };

                string? requestJson = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(requestJson)) return;

                OnRequestReceived?.Invoke(requestJson);
                Log($"Received: {requestJson}");

                TcpRequest? request = null;
                try
                {
                    request = JsonSerializer.Deserialize<TcpRequest>(requestJson);
                }
                catch
                {
                    var errorResp = new TcpResponse(false, "Invalid JSON payload.");
                    await writer.WriteLineAsync(JsonSerializer.Serialize(errorResp));
                    return;
                }

                TcpResponse response = DispatchAction(request!);
                await writer.WriteLineAsync(JsonSerializer.Serialize(response));
            }
            catch (Exception ex)
            {
                Log($"Handler error: {ex.Message}");
            }
            finally
            {
                client.Dispose();
                Log($"Client disconnected: {remoteEp}");
            }
        }

        private static TcpResponse DispatchAction(TcpRequest request) =>
            request.Action?.ToUpperInvariant() switch
            {
                "PING"   => new TcpResponse(true,  "PONG"),
                "STATUS" => new TcpResponse(true,  "Server is running."),
                _        => new TcpResponse(false, $"Unknown action: {request.Action}")
            };

        private void Log(string message)
        {
            string stamped = $"[{DateTime.Now:HH:mm:ss}] {message}";
            OnLogMessage?.Invoke(stamped);
            System.Diagnostics.Debug.WriteLine(stamped);
        }

        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _cts.Dispose();
            _disposed = true;
        }
    }
}
