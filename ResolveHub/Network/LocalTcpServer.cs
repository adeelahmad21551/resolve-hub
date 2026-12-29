using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ResolveHub.Config;
using ResolveHub.Data;

namespace ResolveHub.Network
{
    public record TcpRequest(string Action, JsonElement? Payload);

    public record TcpResponse(bool Success, string Message, JsonElement? Data = null);

    public sealed class LocalTcpServer : IDisposable
    {
        private static int _activeHostCount;

        private TcpListener?            _listener;
        private CancellationTokenSource _cts = new();
        private DatabaseService?        _db;
        private bool                    _isHost;
        private bool                    _disposed;
        private long                    _totalRequests;
        private readonly ConcurrentDictionary<string, DateTime> _knownClients = new();

        public event Action<string>? OnRequestReceived;
        public event Action<string>? OnLogMessage;
        public event Action<long, int>? OnStatsChanged;

        public long TotalRequests     => Interlocked.Read(ref _totalRequests);
        public int  UniqueClientCount => _knownClients.Count;
        public bool IsListening       => _listener is not null;

        public void Start()
        {
            if (_listener is not null) return;
            if (Volatile.Read(ref _activeHostCount) > 0)
            {
                Log($"TCP loopback skipped (host server already listening on port {AppSettings.TcpPort}).");
                return;
            }

            try
            {
                if (_cts.IsCancellationRequested)
                {
                    _cts.Dispose();
                    _cts = new CancellationTokenSource();
                }

                var endpoint = new IPEndPoint(IPAddress.Loopback, AppSettings.TcpPort);
                _listener    = new TcpListener(endpoint);
                _listener.Start();

                Log($"TCP server started on {AppSettings.TcpHost}:{AppSettings.TcpPort}");
                Task.Run(AcceptLoopAsync, _cts.Token);
            }
            catch (SocketException ex)
            {
                _listener = null;
                Log($"TCP loopback standby (port {AppSettings.TcpPort} in use: {ex.Message})");
            }
        }

        public void StartHost(DatabaseService db, int port = AppSettings.TcpPort, bool listenOnAllInterfaces = true)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            if (_listener is not null) return;

            if (_cts.IsCancellationRequested)
            {
                _cts.Dispose();
                _cts = new CancellationTokenSource();
            }

            IPAddress bindAddr = listenOnAllInterfaces ? IPAddress.Any : IPAddress.Loopback;
            var endpoint = new IPEndPoint(bindAddr, port);
            _listener = new TcpListener(endpoint);
            _listener.Start();
            _isHost = true;
            Interlocked.Increment(ref _activeHostCount);

            Log($"HOST SERVER listening on {bindAddr}:{port} (LAN IPv4: {string.Join(", ", AppSettings.GetLocalIPv4Addresses())})");
            Task.Run(AcceptLoopAsync, _cts.Token);
        }

        public void Stop()
        {
            try { _cts.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            if (_listener is not null && _isHost)
            {
                Interlocked.Decrement(ref _activeHostCount);
                _isHost = false;
            }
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
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (!_cts.IsCancellationRequested)
                        Log($"Accept error: {ex.Message}");
                }
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            string remoteEp = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
            string clientIp = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? remoteEp;
            _knownClients[clientIp] = DateTime.UtcNow;

            try
            {
                await using NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
                    { AutoFlush = true };

                string? requestJson = await reader.ReadLineAsync();
                if (string.IsNullOrWhiteSpace(requestJson)) return;

                OnRequestReceived?.Invoke(requestJson);

                TcpRequest? request;
                try
                {
                    request = JsonSerializer.Deserialize<TcpRequest>(requestJson, LocalTcpClient.JsonOptions);
                }
                catch
                {
                    var errorResp = new TcpResponse(false, "Invalid JSON payload.");
                    await writer.WriteLineAsync(JsonSerializer.Serialize(errorResp, LocalTcpClient.JsonOptions));
                    Log($"{clientIp} -> INVALID_JSON");
                    return;
                }

                if (request is null)
                {
                    var errorResp = new TcpResponse(false, "Empty request.");
                    await writer.WriteLineAsync(JsonSerializer.Serialize(errorResp, LocalTcpClient.JsonOptions));
                    return;
                }

                var sw = Stopwatch.StartNew();
                TcpResponse response = DispatchAction(request);
                sw.Stop();

                long total = Interlocked.Increment(ref _totalRequests);
                OnStatsChanged?.Invoke(total, _knownClients.Count);

                string label = request.Action?.ToUpperInvariant() ?? "UNKNOWN";
                if (label == "DB_CALL" && request.Payload.HasValue &&
                    request.Payload.Value.TryGetProperty("Method", out var mProp))
                {
                    label = $"DB:{mProp.GetString()}";
                }

                Log($"{clientIp}  |  {label}  |  {(response.Success ? "OK" : $"ERR: {response.Message}")}  ({sw.ElapsedMilliseconds} ms)");

                await writer.WriteLineAsync(JsonSerializer.Serialize(response, LocalTcpClient.JsonOptions));
            }
            catch (Exception ex)
            {
                Log($"Client {clientIp} error: {ex.Message}");
            }
            finally
            {
                client.Dispose();
            }
        }

        private TcpResponse DispatchAction(TcpRequest request)
        {
            string action = request.Action?.ToUpperInvariant() ?? "";
            switch (action)
            {
                case "PING":
                    return new TcpResponse(true, "PONG");

                case "STATUS":
                    return new TcpResponse(true, _db is not null
                        ? $"ResolveHub Host Server online ({TotalRequests} requests served)."
                        : "Server is running.");

                case "INFO":
                {
                    var info = new
                    {
                        MachineName   = Environment.MachineName,
                        IpAddresses   = AppSettings.GetLocalIPv4Addresses(),
                        Port          = AppSettings.TcpPort,
                        TotalRequests = TotalRequests,
                        ClientsSeen   = _knownClients.Keys.OrderBy(k => k).ToArray(),
                        HasDatabase   = _db is not null
                    };
                    var el = JsonDocument.Parse(JsonSerializer.Serialize(info, LocalTcpClient.JsonOptions)).RootElement;
                    return new TcpResponse(true, "Server info", el);
                }

                case "DB_CALL":
                    if (_db is null)
                        return new TcpResponse(false, "Connected endpoint is running in client-only mode without host database access.");
                    return DatabaseRpcDispatcher.Execute(_db, request.Payload);

                default:
                    return new TcpResponse(false, $"Unknown action: {request.Action}");
            }
        }

        private void Log(string message)
        {
            string stamped = $"[{DateTime.Now:HH:mm:ss}] {message}";
            OnLogMessage?.Invoke(stamped);
            Debug.WriteLine(stamped);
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
