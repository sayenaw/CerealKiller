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

        private readonly Dictionary<uint, SteamConnection> _pendingByConnId = new();
        private readonly Dictionary<int, SteamConnection> _peerIdToConnection = new();
        private readonly Dictionary<uint, int> _connIdToPeerId = new();
        private readonly Queue<SteamPacket> _incomingPackets = new();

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

            SendType sendType = SteamTransferHelper.ToSteamSendType(_transferMode);

            if (!_isServer)
            {
                if (_serverConnection == null || _connectionStatus != ConnectionStatus.Connected)
                {
                    return Error.Unavailable;
                }

                Result res = _serverConnection.Send(pBuffer, sendType, _transferChannel);
                return res == Result.OK ? Error.Ok : Error.Failed;
            }

            // Host routing: 0 = broadcast all, <0 = broadcast excluding abs(target), >0 = unicast
            if (_targetPeer == 0)
            {
                foreach (var kv in _peerIdToConnection)
                {
                    kv.Value.Send(pBuffer, sendType, _transferChannel);
                }
                return Error.Ok;
            }

            if (_targetPeer < 0)
            {
                int excludePeerId = Math.Abs(_targetPeer);
                foreach (var kv in _peerIdToConnection)
                {
                    if (kv.Key == excludePeerId) continue;
                    kv.Value.Send(pBuffer, sendType, _transferChannel);
                }
                return Error.Ok;
            }

            if (_peerIdToConnection.TryGetValue(_targetPeer, out SteamConnection targetConn))
            {
                Result res = targetConn.Send(pBuffer, sendType, _transferChannel);
                return res == Result.OK ? Error.Ok : Error.Failed;
            }

            return Error.DoesNotExist;
        }

        public override int _GetAvailablePacketCount()
        {
            return _incomingPackets.Count;
        }

        public override int _GetMaxPacketSize()
        {
            return MaxPacketBytes;
        }

        public override int _GetPacketPeer()
        {
            return _incomingPackets.Count > 0 ? _incomingPackets.Peek().SenderPeerId : HostPeerId;
        }

        public override int _GetPacketChannel()
        {
            return _incomingPackets.Count > 0 ? _incomingPackets.Peek().Channel : 0;
        }

        public override TransferModeEnum _GetPacketMode()
        {
            return _incomingPackets.Count > 0 ? _incomingPackets.Peek().TransferMode : TransferModeEnum.Reliable;
        }

        public override void _SetTransferChannel(int pChannel)
        {
            _transferChannel = Math.Max(0, pChannel);
        }

        public override int _GetTransferChannel()
        {
            return _transferChannel;
        }

        public override void _SetTransferMode(TransferModeEnum pMode)
        {
            _transferMode = pMode;
        }

        public override TransferModeEnum _GetTransferMode()
        {
            return _transferMode;
        }

        public override void _SetTargetPeer(int pPeer)
        {
            _targetPeer = pPeer;
        }

        public override void _SetRefuseNewConnections(bool pEnable)
        {
            _refuseNewConnections = pEnable;
            if (_socketManager != null) _socketManager.RefuseNewConnections = pEnable;
        }

        public override bool _IsRefusingNewConnections()
        {
            return _refuseNewConnections;
        }

        public override bool _IsServer()
        {
            return _isServer;
        }

        public override bool _IsServerRelaySupported()
        {
            return true;
        }

        public override void _Poll()
        {
            if (!_isActive) return;

            if (_isServer)
            {
                PollHost();
            }
            else
            {
                PollClient();
            }
        }

        private void PollHost()
        {
            if (_socketManager == null) return;

            _socketManager.Receive(64, false);

            _tmpHostConnected.Clear();
            _tmpHostDisconnected.Clear();
            _tmpHostMessages.Clear();
            _socketManager.DrainEvents(_tmpHostConnected, _tmpHostDisconnected, _tmpHostMessages);

            for (int i = 0; i < _tmpHostConnected.Count; i++)
            {
                var ev = _tmpHostConnected[i];
                var pending = new SteamConnection(ev.Connection, ev.RemoteSteamId, 0);
                _pendingByConnId[ev.Connection.Id] = pending;
                pending.Send(SteamHandshakeCodec.Encode(HostPeerId), SendType.Reliable, 0);
                GD.Print($"[SteamMultiplayerPeer] Incoming connection {ev.Connection.Id} from {ev.RemoteSteamId}, sent host handshake.");
            }

            for (int i = 0; i < _tmpHostMessages.Count; i++)
            {
                var ev = _tmpHostMessages[i];

                if (_connIdToPeerId.TryGetValue(ev.ConnectionId, out int knownPeerId))
                {
                    if (SteamHandshakeCodec.TryDecode(ev.Data, out _)) continue;
                    _incomingPackets.Enqueue(new SteamPacket(ev.Data, knownPeerId, ev.Channel, TransferModeEnum.Reliable));
                    continue;
                }

                if (_pendingByConnId.TryGetValue(ev.ConnectionId, out SteamConnection pending) &&
                    SteamHandshakeCodec.TryDecode(ev.Data, out int clientPeerId) &&
                    clientPeerId > HostPeerId)
                {
                    _pendingByConnId.Remove(ev.ConnectionId);

                    if (_peerIdToConnection.TryGetValue(clientPeerId, out SteamConnection existing))
                    {
                        GD.PushWarning($"[SteamMultiplayerPeer] Duplicate peer ID {clientPeerId}, rejecting new connection.");
                        pending.Close(0, "Duplicate peer ID");
                        continue;
                    }

                    pending.PeerId = clientPeerId;
                    _peerIdToConnection[clientPeerId] = pending;
                    _connIdToPeerId[ev.ConnectionId] = clientPeerId;
                    GD.Print($"[SteamMultiplayerPeer] Handshake complete: peer {clientPeerId} ({pending.RemoteSteamId}).");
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

            _connectionManager.Receive(64, false);

            _tmpClientMessages.Clear();
            _connectionManager.DrainEvents(out bool connected, out bool disconnected, _tmpClientMessages);

            if (connected)
            {
                _serverConnection = new SteamConnection(_connectionManager.Connection, _connectionManager.ConnectionInfo.Identity.SteamId, HostPeerId);
                _serverConnection.Send(SteamHandshakeCodec.Encode(_uniqueId), SendType.Reliable, 0);
                GD.Print($"[SteamMultiplayerPeer] Relay connected to host, sent handshake PeerId={_uniqueId}.");
            }

            for (int i = 0; i < _tmpClientMessages.Count; i++)
            {
                var ev = _tmpClientMessages[i];

                if (_connectionStatus != ConnectionStatus.Connected)
                {
                    if (SteamHandshakeCodec.TryDecode(ev.Data, out int serverPeerId) && serverPeerId == HostPeerId)
                    {
                        if (_serverConnection == null)
                        {
                            _serverConnection = new SteamConnection(_connectionManager.Connection, _connectionManager.ConnectionInfo.Identity.SteamId, HostPeerId);
                        }
                        _peerIdToConnection[HostPeerId] = _serverConnection;
                        _connIdToPeerId[_serverConnection.ConnectionId] = HostPeerId;
                        _connectionStatus = ConnectionStatus.Connected;
                        GD.Print($"[SteamMultiplayerPeer] Host handshake received! Connected as PeerId={_uniqueId}.");
                        EmitSignal(SignalName.PeerConnected, HostPeerId);
                    }
                    continue;
                }

                if (SteamHandshakeCodec.TryDecode(ev.Data, out _)) continue;
                _incomingPackets.Enqueue(new SteamPacket(ev.Data, HostPeerId, ev.Channel, TransferModeEnum.Reliable));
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
            _connectionStatus = ConnectionStatus.Disconnected;
        }

        public override int _GetUniqueId()
        {
            return _uniqueId;
        }

        public override ConnectionStatus _GetConnectionStatus()
        {
            return _connectionStatus;
        }
    }
}
