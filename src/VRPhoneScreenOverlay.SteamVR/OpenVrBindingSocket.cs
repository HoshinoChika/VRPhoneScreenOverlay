using System.Net.WebSockets;
using System.Text.Json.Nodes;

namespace VRPhoneScreenOverlay.SteamVR;

internal static class OpenVrBindingSocket
{
    public static Task ConnectAsync(ClientWebSocket socket, CancellationToken token)
    {
        socket.Options.Proxy = null;
        socket.Options.SetRequestHeader("Origin", "http://localhost:27062");
        return socket.ConnectAsync(new Uri("ws://127.0.0.1:27062/"), token);
    }

    public static async Task<JsonNode?> ReceiveAsync(WebSocket socket, int maximumBytes, string invalidMessage, CancellationToken token)
    {
        using MemoryStream message = new();
        byte[] buffer = new byte[4096];
        while (true)
        {
            ValueWebSocketReceiveResult result = await socket.ReceiveAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (result.MessageType != WebSocketMessageType.Text || message.Length + result.Count > maximumBytes)
            { throw new InvalidDataException(invalidMessage); }
            await message.WriteAsync(buffer.AsMemory(0, result.Count), token).ConfigureAwait(false);
            if (result.EndOfMessage) { return JsonNode.Parse(message.GetBuffer().AsSpan(0, (int)message.Length)); }
        }
    }
}
