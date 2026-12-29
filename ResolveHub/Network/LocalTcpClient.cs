using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ResolveHub.Config;

namespace ResolveHub.Network
{
    public static class LocalTcpClient
    {
        internal static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public static Task<TcpResponse> SendAsync(string action, object? payload = null) =>
            SendAsync(AppSettings.ServerHost, AppSettings.ServerPort, action, payload);

        public static TcpResponse Send(string host, int port, string action, object? payload = null) =>
            Task.Run(() => SendAsync(host, port, action, payload)).GetAwaiter().GetResult();

        public static async Task<TcpResponse> SendAsync(string host, int port, string action, object? payload = null)
        {
            string targetHost = string.IsNullOrWhiteSpace(host) ? AppSettings.TcpHost : host.Trim();
            int    targetPort = port is > 0 and <= 65535 ? port : AppSettings.TcpPort;
            string requestJson = BuildRequest(action, payload);

            try
            {
                using var client = new TcpClient();
                client.SendTimeout    = AppSettings.TcpTimeout;
                client.ReceiveTimeout = AppSettings.TcpTimeout;

                using var connectCts = new System.Threading.CancellationTokenSource(AppSettings.TcpTimeout);
                await client.ConnectAsync(targetHost, targetPort, connectCts.Token);

                await using NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
                    { AutoFlush = true };

                await writer.WriteLineAsync(requestJson);

                string? responseJson = await reader.ReadLineAsync();

                if (string.IsNullOrWhiteSpace(responseJson))
                    return new TcpResponse(false, "Empty response from server.");

                return JsonSerializer.Deserialize<TcpResponse>(responseJson, JsonOptions)
                    ?? new TcpResponse(false, "Failed to parse server response.");
            }
            catch (OperationCanceledException)
            {
                return new TcpResponse(false, $"Connection to {targetHost}:{targetPort} timed out.");
            }
            catch (SocketException ex)
            {
                return new TcpResponse(false, $"Connection to {targetHost}:{targetPort} failed: {ex.Message}");
            }
            catch (Exception ex)
            {
                return new TcpResponse(false, $"Unexpected network error: {ex.Message}");
            }
        }

        private static string BuildRequest(string action, object? payload)
        {
            JsonElement? payloadElement = null;
            if (payload is not null)
            {
                string payloadJson = JsonSerializer.Serialize(payload, JsonOptions);
                payloadElement     = JsonDocument.Parse(payloadJson).RootElement;
            }

            var request = new TcpRequest(action, payloadElement);
            return JsonSerializer.Serialize(request, JsonOptions);
        }
    }
}
