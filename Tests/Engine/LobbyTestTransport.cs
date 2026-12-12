using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.TestSupport;

// 无法使用本地 UDP 的环境。保留双进程、游戏消息总线和序列化，只替换传输层和连接握手。
internal sealed class LobbyTestTransport(string dir, bool host)
{
    private int sent, received;

    private void Send(byte[] bytes, int length, NetTransferMode mode, int channel)
    {
        string file = Path.Combine(dir, $"{host}-{sent++}.packet");
        using (var writer = new BinaryWriter(File.Create(file + ".tmp")))
        {
            writer.Write((int)mode);
            writer.Write(channel);
            writer.Write(bytes, 0, length);
        }
        File.Move(file + ".tmp", file);
    }

    private void Pump(INetHandler handler)
    {
        string file = Path.Combine(dir, $"{!host}-{received}.packet");
        if (!File.Exists(file)) return;
        received++;
        using var reader = new BinaryReader(File.OpenRead(file));
        var mode = (NetTransferMode)reader.ReadInt32();
        int channel = reader.ReadInt32();
        handler.OnPacketReceived(host ? 2ul : 1ul, reader.ReadBytes((int)reader.BaseStream.Length - 8), mode, channel);
    }

    public async Task<INetGameService> Connect(Godot.Timer timer)
    {
        var version = PeerVersionInfo.LocalDefault();
        if (host)
        {
            var server = new NetHostGameService(version);
            await server.StartTestHost(new Host(server, this), 2);
            server.HandshakeSucceeded(2, version);
            server.SetPeerReadyForBroadcasting(2);
            timer.Timeout += () => Pump(server);
            return server;
        }
        var client = new NetClientGameService(version);
        client.Initialize(new Client(client, this), PlatformType.None);
        client.HandshakeSucceeded(1, version);
        timer.Timeout += () => Pump(client);
        return client;
    }

    private sealed class Host(INetHostHandler handler, LobbyTestTransport wire) : AbstractTestNetHost(handler)
    {
        public override ulong NetId => 1;
        public override bool IsConnected => true;
        public override IEnumerable<ulong> ConnectedPeerIds => [2ul];
        public override Task<NetErrorInfo?> StartHost(int maxClients) => Task.FromResult<NetErrorInfo?>(null);
        public override void Update() { }
        public override void SetHostIsClosed(bool isClosed) { }
        public override void SendMessageToClient(ulong peerId, byte[] bytes, int length, NetTransferMode mode, int channel = 0)
            => wire.Send(bytes, length, mode, channel);
        public override void SendMessageToAll(byte[] bytes, int length, NetTransferMode mode, int channel = 0)
            => wire.Send(bytes, length, mode, channel);
        public override void DisconnectClient(ulong peerId, NetError reason, bool now = false, string? debugReason = null) { }
        public override void StopHost(NetError reason, bool now = false) { }
        public override string? GetRawLobbyIdentifier() => null;
    }

    private sealed class Client(INetClientHandler handler, LobbyTestTransport wire) : NetClient(handler)
    {
        public override bool IsConnected => true;
        public override ulong NetId => 2;
        public override ulong HostNetId => 1;
        public override void Update() { }
        public override void SendMessageToHost(byte[] bytes, int length, NetTransferMode mode, int channel = 0)
            => wire.Send(bytes, length, mode, channel);
        public override void DisconnectFromHost(NetError reason, bool now = false) { }
        public override string? GetRawLobbyIdentifier() => null;
    }
}
