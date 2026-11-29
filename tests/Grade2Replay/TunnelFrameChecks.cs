using System.Net.WebSockets;
using MODAC2.Server;

internal static class TunnelFrameChecks
{
    internal static async Task Run(Action<bool, string> check)
    {
        using var socket = new Pieces((new byte[] { 2, 3 }, false), (new byte[] { 4 }, false), (new byte[] { 5, 6 }, true));
        var buffer = new byte[16];
        var result = await TunnelFrames.ReceiveAsync(socket, buffer, CancellationToken.None);
        check(result.Count == 5 && result.EndOfMessage && buffer[..5].SequenceEqual(new byte[] { 2, 3, 4, 5, 6 }),
            "fragmented WebSocket messages are reassembled before their channel or authentication fields are read");
        using var large = new Pieces((new byte[8], false), (new byte[8], true));
        try { await TunnelFrames.ReceiveAsync(large, new byte[8], CancellationToken.None); check(false, "oversized message rejected"); }
        catch (InvalidDataException) { check(true, "oversized fragmented WebSocket messages cannot overflow the bridge buffer"); }
    }

    private sealed class Pieces(params (byte[] Bytes, bool End)[] parts) : WebSocket
    {
        private int _at;
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => WebSocketState.Open;
        public override string? SubProtocol => null;
        public override void Abort() { }
        public override void Dispose() { }
        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) => Task.CompletedTask;
        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            var part = parts[_at++]; part.Bytes.CopyTo(buffer.AsSpan());
            return Task.FromResult(new WebSocketReceiveResult(part.Bytes.Length, WebSocketMessageType.Binary, part.End));
        }
    }
}
