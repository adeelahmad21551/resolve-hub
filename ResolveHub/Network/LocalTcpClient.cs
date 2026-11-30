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

        public static async Task<TcpResponse> SendAsync(string action, object? payload = null)
        {
            string requestJson = BuildRequest(action, payload);

            try
            {
                using var client = new TcpClient();
                client.SendTimeout    = AppSettings.TcpTimeout;
                client.ReceiveTimeout = AppSettings.TcpTimeout;

                await client.ConnectAsync(AppSettings.TcpHost, AppSettings.TcpPort);

                await using NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true)
                    { AutoFlush = true };

                await writer.WriteLineAsync(requestJson);

                string? responseJson = await reader.ReadLineAsync();

                if (string.IsNullOrWhiteSpace(responseJson))
                    return new TcpResponse(false, "Empty response from server.");

                return JsonSerializer.Deserialize<TcpResponse>(responseJson)
                    ?? new TcpResponse(false, "Failed to parse server response.");
            }
            catch (SocketException ex)
            {

                return new TcpResponse(false, $"Connection failed: {ex.Message}");
            }
            catch (Exception ex)
            {
                return new TcpResponse(false, $"Unexpected error: {ex.Message}");
            }
        }

        private static string BuildRequest(string action, object? payload)
        {

            JsonElement? payloadElement = null;
            if (payload is not null)
            {
                string payloadJson = JsonSerializer.Serialize(payload);
                payloadElement     = JsonDocument.Parse(payloadJson).RootElement;
            }

            var request = new TcpRequest(action, payloadElement);
            return JsonSerializer.Serialize(request);
        }
    }
}
