using Godot;
using System;
using System.Collections.Generic;
using Steamworks;
using Steamworks.Data;

namespace Gameplay.Multiplayer.Steam
{
    public partial class SteamMultiplayerPeer : MultiplayerPeerExtension
    {
        private const int MaxPacketBytes = 512 * 1024;
        private const int HostPeerId = 1;
        private const double ClientHelloRetrySec = 0.45;
        private const double ClientConnectTimeoutSec = 15.0;

        private bool _isActive;
        private bool _isServer;
        private int _uniqueId;
        private int _targetPeer;
        private int _transferChannel;
        private TransferModeEnum _transferMode = TransferModeEnum.Reliable;
        private bool _refuseNewConnections;
        private ConnectionStatus _connectionStatus = ConnectionStatus.Disconnected;

        private CerealSteamSocketManager _socketManager;
        private CerealSteamConnectionManager _connectionManager;
        private SteamConnection _serverConnection;
        private double _connectStartedSec;
        private double _nextHelloRetrySec;

        private readonly Dictionary<uint, SteamConnection> _pendingByConnId = new();
        private readonly Dictionary<int, SteamConnection> _peerIdToConnection = new();
        private readonly Dictionary<uint, int> _connIdToPeerId = new();
        private readonly Queue<SteamPacket> _incomingPackets = new();
        private readonly Queue<SteamPacket> _preConnectPackets = new();

        private readonly List<CerealSteamSocketManager.ConnectedEvent> _tmpHostConnected = new();
        private readonly List<CerealSteamSocketManager.DisconnectedEvent> _tmpHostDisconnected = new();
        private readonly List<CerealSteamSocketManager.MessageEvent> _tmpHostMessages = new();
        private readonly List<CerealSteamConnectionManager.MessageEvent> _tmpClientMessages = new();

        public Error CreateHost(SteamId selfSteamId)
        {
            if (_isActive) _Close();

            try
            {
                _socketManager = SteamNetworkingSockets.CreateRelaySocket<CerealSteamSocketManager>(0);
                if (_socketManager == null)
                {
                    GD.PushError("[SteamMultiplayerPeer] CreateRelaySocket returned null.");
                    return Error.CantCreate;
                }

                _socketManager.RefuseNewConnections = _refuseNewConnections;
                _isServer = true;
                _uniqueId = HostPeerId;
                _connectionStatus = ConnectionStatus.Connected;
                _isActive = true;
                GD.Print($"[SteamMultiplayerPeer] Host relay socket ready (SteamId {selfSteamId}, PeerId {HostPeerId}).");
                return Error.Ok;
            }
            catch (Exception ex)
            {
                GD.PushError($"[SteamMultiplayerPeer] CreateHost failed: {ex.Message}");
                _Close();
                return Error.CantCreate;
            }
        }

        public Error CreateClient(SteamId selfSteamId, SteamId hostSteamId)
        {
            if (_isActive) _Close();
            if (hostSteamId.Value == 0)
            {
                GD.PushError("[SteamMultiplayerPeer] Invalid host SteamId.");
                return Error.InvalidParameter;
            }

            try
            {
                _connectionManager = SteamNetworkingSockets.ConnectRelay<CerealSteamConnectionManager>(hostSteamId, 0);
                if (_connectionManager == null)
                {
                    GD.PushError("[SteamMultiplayerPeer] ConnectRelay returned null.");
                    return Error.CantConnect;
                }

                uint rawId = GenerateUniqueId();
                int peerId = (int)(rawId & 0x7FFFFFFFu);
                if (peerId < 2) peerId += 2;

                _isServer = false;
                _uniqueId = peerId;
                _connectionStatus = ConnectionStatus.Connecting;
                _connectStartedSec = Time.GetTicksMsec() / 1000.0;
                _nextHelloRetrySec = _connectStartedSec + ClientHelloRetrySec;
                _isActive = true;
                GD.Print($"[SteamMultiplayerPeer] Connecting to host {hostSteamId} (local SteamId {selfSteamId}, PeerId {_uniqueId})...");
                return Error.Ok;
            }
            catch (Exception ex)
            {
                GD.PushError($"[SteamMultiplayerPeer] CreateClient failed: {ex.Message}");
                _Close();
                return Error.CantConnect;
            }
        }

        public override byte[] _GetPacketScript()
        {
            if (_incomingPackets.Count == 0) return Array.Empty<byte>();
            return _incomingPackets.Dequeue().Data;
        }

        public override Error _PutPacketScript(byte[] pBuffer)
        {
            if (!_isActive || pBuffer == null || pBuffer.Length == 0) return Error.Unconfigured;
            if (pBuffer.Length > MaxPacketBytes) return Error.OutOfMemory;

            byte[] framed = SteamWireCodec.EncodeData(_transferChannel, _transferMode, pBuffer);
            SendType sendType = SteamTransferHelper.ToSteamSendType(_transferMode);

            if (!_isServer)
            {
                if (_serverConnection == null || _connectionStatus != ConnectionStatus.Connected)
                {
                    return Error.Unavailable;
                }

                Result res = _serverConnection.Send(framed, sendType);
                return res == Result.OK ? Error.Ok : Error.Failed;
            }

            // Host routing: 0 = broadcast all, <0 = broadcast excluding abs(target), >0 = unicast
            if (_targetPeer == 0)
            {
                foreach (var kv in _peerIdToConnection)
                {
                    kv.Value.Send(framed, sendType);
                }
                return Error.Ok;
            }

            if (_targetPeer < 0)
            {
                int excludePeerId = Math.Abs(_targetPeer);
                foreach (var kv in _peerIdToConnection)
                {
                    if (kv.Key == excludePeerId) continue;
                    kv.Value.Send(framed, sendType);
                }
                return Error.Ok;
            }

            if (_peerIdToConnection.TryGetValue(_targetPeer, out SteamConnection targetConn))
            {
                Result res = targetConn.Send(framed, sendType);
                return res == Result.OK ? Error.Ok : Error.Failed;
            }

            return Error.DoesNotExist;
        }

        public override int _GetAvailablePacketCount() => _incomingPackets.Count;
        public override int _GetMaxPacketSize() => MaxPacketBytes;
        public override int _GetPacketPeer() => _incomingPackets.Count > 0 ? _incomingPackets.Peek().SenderPeerId : HostPeerId;
        public override int _GetPacketChannel() => _incomingPackets.Count > 0 ? _incomingPackets.Peek().Channel : 0;
        public override TransferModeEnum _GetPacketMode() => _incomingPackets.Count > 0 ? _incomingPackets.Peek().TransferMode : TransferModeEnum.Reliable;
        public override void _SetTransferChannel(int pChannel) => _transferChannel = Math.Max(0, pChannel);
        public override int _GetTransferChannel() => _transferChannel;
        public override void _SetTransferMode(TransferModeEnum pMode) => _transferMode = pMode;
        public override TransferModeEnum _GetTransferMode() => _transferMode;
        public override void _SetTargetPeer(int pPeer) => _targetPeer = pPeer;

        public override void _SetRefuseNewConnections(bool pEnable)
        {
            _refuseNewConnections = pEnable;
            if (_socketManager != null) _socketManager.RefuseNewConnections = pEnable;
        }

        public override bool _IsRefusingNewConnections() => _refuseNewConnections;
        public override bool _IsServer() => _isServer;
        public override bool _IsServerRelaySupported() => true;

        public override void _Poll()
        {
            if (!_isActive) return;

            if (_isServer) PollHost();
            else PollClient();
        }

        private void PollHost()
        {
            if (_socketManager == null) return;

            _socketManager.Receive(256, true);

            _tmpHostConnected.Clear();
            _tmpHostDisconnected.Clear();
            _tmpHostMessages.Clear();
            _socketManager.DrainEvents(_tmpHostConnected, _tmpHostDisconnected, _tmpHostMessages);

            for (int i = 0; i < _tmpHostConnected.Count; i++)
            {
                var ev = _tmpHostConnected[i];
                _pendingByConnId[ev.Connection.Id] = new SteamConnection(ev.Connection, ev.RemoteSteamId, 0);
                GD.Print($"[SteamMultiplayerPeer] Incoming connection {ev.Connection.Id} from {ev.RemoteSteamId}, awaiting ClientHello...");
            }

            for (int i = 0; i < _tmpHostMessages.Count; i++)
            {
                var ev = _tmpHostMessages[i];

                // Already-registered peer
                if (_connIdToPeerId.TryGetValue(ev.ConnectionId, out int knownPeerId))
                {
                    if (SteamWireCodec.TryDecodeControl(ev.Data, out SteamFrameKind ctrlKind, out _)
                        && ctrlKind == SteamFrameKind.ClientHello)
                    {
                        // Idempotent retry ACK in case the first ServerAck raced
                        if (_peerIdToConnection.TryGetValue(knownPeerId, out SteamConnection existingConn))
                        {
                            existingConn.Send(SteamWireCodec.EncodeServerAck(HostPeerId), SendType.Reliable | SendType.NoNagle);
                            existingConn.Flush();
                        }
                        continue;
                    }

                    if (SteamWireCodec.TryDecodeData(ev.Data, out int channel, out TransferModeEnum mode, out byte[] payload))
                    {
                        _incomingPackets.Enqueue(new SteamPacket(payload, knownPeerId, channel, mode));
                    }
                    continue;
                }

                // Pending connection completing 2-step handshake: ClientHello -> PeerConnected -> ServerAck
                if (_pendingByConnId.TryGetValue(ev.ConnectionId, out SteamConnection pending) &&
                    SteamWireCodec.TryDecodeControl(ev.Data, out SteamFrameKind kind, out int clientPeerId) &&
                    kind == SteamFrameKind.ClientHello &&
                    clientPeerId > HostPeerId)
                {
                    _pendingByConnId.Remove(ev.ConnectionId);

                    if (_peerIdToConnection.ContainsKey(clientPeerId))
                    {
                        GD.PushWarning($"[SteamMultiplayerPeer] Duplicate peer ID {clientPeerId}, rejecting new connection.");
                        pending.Close(0, "Duplicate peer ID");
                        continue;
                    }

                    pending.PeerId = clientPeerId;
                    _peerIdToConnection[clientPeerId] = pending;
                    _connIdToPeerId[ev.ConnectionId] = clientPeerId;
                    GD.Print($"[SteamMultiplayerPeer] Handshake complete: peer {clientPeerId} ({pending.RemoteSteamId}). Sending ServerAck.");
                    // Send ServerAck BEFORE emitting PeerConnected so SceneMultiplayer's SYS_COMMAND_ADD_PEER packets
                    // never race ahead of the handshake acknowledgment on the joining client!
                    pending.Send(SteamWireCodec.EncodeServerAck(HostPeerId), SendType.Reliable | SendType.NoNagle);
                    pending.Flush();
                    EmitSignal(SignalName.PeerConnected, clientPeerId);
                }
            }

            for (int i = 0; i < _tmpHostDisconnected.Count; i++)
            {
                var ev = _tmpHostDisconnected[i];
                _pendingByConnId.Remove(ev.ConnectionId);

                if (_connIdToPeerId.TryGetValue(ev.ConnectionId, out int peerId))
                {
                    _connIdToPeerId.Remove(ev.ConnectionId);
                    _peerIdToConnection.Remove(peerId);
                    GD.Print($"[SteamMultiplayerPeer] Peer {peerId} disconnected.");
                    EmitSignal(SignalName.PeerDisconnected, peerId);
                }
            }
        }

        private void PollClient()
        {
            if (_connectionManager == null) return;

            double nowSec = Time.GetTicksMsec() / 1000.0;
            _connectionManager.Receive(128, true);

            _tmpClientMessages.Clear();
            _connectionManager.DrainEvents(out bool connected, out bool disconnected, _tmpClientMessages);

            if (connected)
            {
                _serverConnection = new SteamConnection(_connectionManager.Connection, _connectionManager.ConnectionInfo.Identity.SteamId, HostPeerId);
                _serverConnection.Send(SteamWireCodec.EncodeClientHello(_uniqueId), SendType.Reliable | SendType.NoNagle);
                _serverConnection.Flush();
                _nextHelloRetrySec = nowSec + ClientHelloRetrySec;
                GD.Print($"[SteamMultiplayerPeer] Relay connected to host, sent ClientHello PeerId={_uniqueId}.");
            }

            for (int i = 0; i < _tmpClientMessages.Count; i++)
            {
                var ev = _tmpClientMessages[i];

                if (_connectionStatus != ConnectionStatus.Connected)
                {
                    if (SteamWireCodec.TryDecodeControl(ev.Data, out SteamFrameKind kind, out int serverPeerId) &&
                        kind == SteamFrameKind.ServerAck &&
                        serverPeerId == HostPeerId)
                    {
                        if (_serverConnection == null)
                        {
                            _serverConnection = new SteamConnection(_connectionManager.Connection, _connectionManager.ConnectionInfo.Identity.SteamId, HostPeerId);
                        }
                        _peerIdToConnection[HostPeerId] = _serverConnection;
                        _connIdToPeerId[_serverConnection.ConnectionId] = HostPeerId;
                        _connectionStatus = ConnectionStatus.Connected;
                        GD.Print($"[SteamMultiplayerPeer] ServerAck received! Connected as PeerId={_uniqueId}.");
                        EmitSignal(SignalName.PeerConnected, HostPeerId);
                        while (_preConnectPackets.Count > 0)
                        {
                            _incomingPackets.Enqueue(_preConnectPackets.Dequeue());
                        }
                    }
                    else if (SteamWireCodec.TryDecodeData(ev.Data, out int preCh, out TransferModeEnum preMode, out byte[] prePayload))
                    {
                        _preConnectPackets.Enqueue(new SteamPacket(prePayload, HostPeerId, preCh, preMode));
                    }
                    continue;
                }

                if (SteamWireCodec.TryDecodeData(ev.Data, out int channel, out TransferModeEnum mode, out byte[] payload))
                {
                    _incomingPackets.Enqueue(new SteamPacket(payload, HostPeerId, channel, mode));
                }
            }

            if (_connectionStatus == ConnectionStatus.Connecting)
            {
                if (_serverConnection != null && nowSec >= _nextHelloRetrySec)
                {
                    _serverConnection.Send(SteamWireCodec.EncodeClientHello(_uniqueId), SendType.Reliable | SendType.NoNagle);
                    _serverConnection.Flush();
                    _nextHelloRetrySec = nowSec + ClientHelloRetrySec;
                }

                if ((nowSec - _connectStartedSec) >= ClientConnectTimeoutSec)
                {
                    GD.PushWarning("[SteamMultiplayerPeer] Timed out waiting for host ServerAck (15s).");
                    _Close();
                    return;
                }
            }

            if (disconnected)
            {
                bool wasConnected = _connectionStatus == ConnectionStatus.Connected;
                GD.Print("[SteamMultiplayerPeer] Connection to host lost.");
                _Close();
                if (wasConnected)
                {
                    EmitSignal(SignalName.PeerDisconnected, HostPeerId);
                }
            }
        }

        public override void _DisconnectPeer(int pPeer, bool pForce)
        {
            if (!_isServer) return;
            if (_peerIdToConnection.TryGetValue(pPeer, out SteamConnection conn))
            {
                _peerIdToConnection.Remove(pPeer);
                _connIdToPeerId.Remove(conn.ConnectionId);
                conn.Close(0, "Disconnected by host");
                EmitSignal(SignalName.PeerDisconnected, pPeer);
            }
        }

        public override void _Close()
        {
            if (!_isActive && _socketManager == null && _connectionManager == null)
            {
                _connectionStatus = ConnectionStatus.Disconnected;
                return;
            }

            _isActive = false;

            foreach (var kv in _peerIdToConnection)
            {
                try { kv.Value.Close(0, "Peer closing"); } catch { }
            }
            foreach (var kv in _pendingByConnId)
            {
                try { kv.Value.Close(0, "Peer closing"); } catch { }
            }

            if (_socketManager != null)
            {
                try { _socketManager.Close(); } catch { }
                _socketManager = null;
            }

            if (_connectionManager != null)
            {
                try { _connectionManager.Close(false, 0, "Client closing"); } catch { }
                _connectionManager = null;
            }

            _serverConnection = null;
            _pendingByConnId.Clear();
            _peerIdToConnection.Clear();
            _connIdToPeerId.Clear();
            _incomingPackets.Clear();
            _preConnectPackets.Clear();
            _connectionStatus = ConnectionStatus.Disconnected;
        }

        public override int _GetUniqueId() => _uniqueId;
        public override ConnectionStatus _GetConnectionStatus() => _connectionStatus;
    }
}
