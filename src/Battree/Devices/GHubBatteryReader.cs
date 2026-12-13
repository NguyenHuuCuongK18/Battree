using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Battree.Core;
using Battree.Infrastructure;

namespace Battree.Devices;

// Optional, read-only local IPC. No database/profile access or vendor-process changes.
internal sealed class GHubBatteryReader
{
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(IReadOnlyList<BatteryReading> direct,
        IReadOnlyList<WindowsDevice> nodes, bool discover, CancellationToken ct)
    {
        var result = new List<BatteryReading>();
        if (Environment.GetEnvironmentVariable("BATTREE_DISABLE_GHUB") == "1") return result;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var socket = new ClientWebSocket();
        socket.Options.Proxy = null;
        socket.Options.AddSubProtocol("json");
        socket.Options.SetRequestHeader("Origin", "file://");
        try
        {
            await socket.ConnectAsync(new("ws://127.0.0.1:9010"), deadline.Token);
            await Send(socket, "devices", "/devices/list", deadline.Token);
            using var devices = await Receive(socket, "devices", deadline.Token);
            if (!devices.RootElement.TryGetProperty("payload", out var payload) ||
                !payload.TryGetProperty("deviceInfos", out var infos)) return result;
            foreach (var info in infos.EnumerateArray())
            {
                if (!info.TryGetProperty("id", out var idField)) continue;
                var id = idField.GetString();
                if (string.IsNullOrWhiteSpace(id)) continue;
                if (info.TryGetProperty("isConnected", out var connected) && connected.ValueKind == JsonValueKind.False) continue;
                if (info.TryGetProperty("state", out var state) && state.GetString() != "ACTIVE") continue;
                if (discover) _known.Add(id);
                if (!_known.Contains(id)) continue;
                if (info.TryGetProperty("capabilities", out var caps) && caps.TryGetProperty("hasBatteryStatus", out var hasBattery)
                    && hasBattery.ValueKind == JsonValueKind.False) continue;
                var name = info.TryGetProperty("extendedDisplayName", out var display) ? display.GetString() : null;
                name ??= info.TryGetProperty("displayName", out display) ? display.GetString() : id;
                if (Environment.GetEnvironmentVariable("BATTREE_TRACE_HID") == "1") AppLog.Write($"G HUB device: {id} {name}");
                await Send(socket, id, $"/battery/{id}/state", deadline.Token);
                using var batteryResponse = await Receive(socket, id, deadline.Token);
                if (!batteryResponse.RootElement.TryGetProperty("payload", out var battery) ||
                    !battery.TryGetProperty("percentage", out var percentage) || !percentage.TryGetInt32(out var p) || p is < 0 or > 100) continue;
                if (battery.TryGetProperty("isBatteryRemoved", out var removed) && removed.ValueKind == JsonValueKind.True) continue;
                bool? charging = battery.TryGetProperty("charging", out var charge) && charge.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? charge.GetBoolean() : null;
                var fullPath = info.TryGetProperty("path", out var pathField) ? pathField.GetString() : null;
                var hardwarePath = fullPath?.Split(':')[0];
                var physical = nodes.FirstOrDefault(n => n.InstanceId.Equals(hardwarePath, StringComparison.OrdinalIgnoreCase));
                var sameName = direct.Where(r => Normalize(r.Name) == Normalize(name!) && r.Source.StartsWith("Logitech", StringComparison.Ordinal) &&
                    (physical is null || r.Id.StartsWith(physical.Identity, StringComparison.OrdinalIgnoreCase))).ToArray();
                var identity = sameName.Length == 1 ? sameName[0].Id : $"ghub:{id}";
                if (physical is not null && sameName.Length != 1)
                {
                    var receiverSlot = fullPath?.Split(':').LastOrDefault();
                    identity = int.TryParse(receiverSlot, out var slot) && slot is >= 0 and < 6
                        ? $"{physical.Identity}/slot:{slot + 1:X2}" : physical.Identity;
                }
                if (Environment.GetEnvironmentVariable("BATTREE_TRACE_HID") == "1") AppLog.Write($"G HUB battery: {name} {p}% charging={charging}");
                var reportedType = info.TryGetProperty("deviceType", out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() : null;
                result.Add(new(identity, name!, DeviceKinds.FromReportedType(name!, reportedType), new(p, Charging: charging), "G HUB battery service", DateTimeOffset.UtcNow));
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        catch (Exception ex) when (ex is WebSocketException or IOException or JsonException or InvalidOperationException)
        { if (Environment.GetEnvironmentVariable("BATTREE_TRACE_HID") == "1") AppLog.Write("G HUB IPC unavailable", ex); }
        return result;
    }

    private static string Normalize(string text) => new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    private static Task Send(ClientWebSocket socket, string id, string path, CancellationToken ct)
        => socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(new { msgId = id, verb = "GET", path })), WebSocketMessageType.Text, true, ct);

    private static async Task<JsonDocument> Receive(ClientWebSocket socket, string id, CancellationToken ct)
    {
        var buffer = new byte[8192];
        while (true)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult received;
            do
            {
                received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (received.MessageType == WebSocketMessageType.Close) throw new IOException("G HUB closed the connection.");
                message.Write(buffer, 0, received.Count);
                if (message.Length > 1024 * 1024) throw new IOException("G HUB response exceeds size limit.");
            } while (!received.EndOfMessage);
            var json = JsonDocument.Parse(message.ToArray());
            if (json.RootElement.TryGetProperty("msgId", out var messageId) && messageId.GetString() == id) return json;
            json.Dispose();
        }
    }
}
