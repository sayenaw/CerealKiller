using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using Steamworks.Data;

namespace Gameplay.Multiplayer.Steam
{
    public sealed class CerealSteamSocketManager : SocketManager
    {
        public bool RefuseNewConnections { get; set; } = false;

        public readonly struct ConnectedEvent
        {
            public readonly Connection Connection;
            public readonly SteamId RemoteSteamId;
            public ConnectedEvent(Connection connection, SteamId remoteSteamId)
            {
                Connection = connection;
                RemoteSteamId = remoteSteamId;
            }
        }

        public readonly struct DisconnectedEvent
        {
            public readonly uint ConnectionId;
            public readonly SteamId RemoteSteamId;
            public DisconnectedEvent(uint connectionId, SteamId remoteSteamId)
            {
                ConnectionId = connectionId;
                RemoteSteamId = remoteSteamId;
            }
        }

        public readonly struct MessageEvent
        {
            public readonly uint ConnectionId;
            public readonly SteamId RemoteSteamId;
            public readonly byte[] Data;
            public readonly int Channel;
            public MessageEvent(uint connectionId, SteamId remoteSteamId, byte[] data, int channel)
            {
                ConnectionId = connectionId;
                RemoteSteamId = remoteSteamId;
                Data = data;
                Channel = channel;
            }
        }

        private readonly Queue<ConnectedEvent> _connected = new();
        private readonly Queue<DisconnectedEvent> _disconnected = new();
        private readonly Queue<MessageEvent> _messages = new();

        public override void OnConnecting(Connection connection, ConnectionInfo info)
        {
            if (RefuseNewConnections)
            {
                connection.Close(false, 0, "Server is not accepting new connections.");
                return;
            }

            // CRITICAL: call base so Facepunch tracks the connection inside Connecting/Connected sets
            base.OnConnecting(connection, info);
            connection.Accept();
        }

        public override void OnConnected(Connection connection, ConnectionInfo info)
        {
            // CRITICAL: base.OnConnected adds the connection to SocketManager.Connected, which Receive() polls!
            base.OnConnected(connection, info);
            _connected.Enqueue(new ConnectedEvent(connection, info.Identity.SteamId));
        }

        public override void OnDisconnected(Connection connection, ConnectionInfo info)
        {
            base.OnDisconnected(connection, info);
            _disconnected.Enqueue(new DisconnectedEvent(connection.Id, info.Identity.SteamId));
        }

        public override void OnMessage(Connection connection, NetIdentity identity, IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            if (data == IntPtr.Zero || size <= 0) return;
            var buffer = new byte[size];
            Marshal.Copy(data, buffer, 0, size);
            _messages.Enqueue(new MessageEvent(connection.Id, identity.SteamId, buffer, channel));
        }

        public void DrainEvents(
            List<ConnectedEvent> outConnected,
            List<DisconnectedEvent> outDisconnected,
            List<MessageEvent> outMessages)
        {
            while (_connected.Count > 0) outConnected.Add(_connected.Dequeue());
            while (_disconnected.Count > 0) outDisconnected.Add(_disconnected.Dequeue());
            while (_messages.Count > 0) outMessages.Add(_messages.Dequeue());
        }
    }

    public sealed class CerealSteamConnectionManager : ConnectionManager
    {
        public readonly struct MessageEvent
        {
            public readonly byte[] Data;
            public readonly int Channel;
            public MessageEvent(byte[] data, int channel)
            {
                Data = data;
                Channel = channel;
            }
        }

        private bool _connectedPending;
        private bool _disconnectedPending;
        private readonly Queue<MessageEvent> _messages = new();

        public override void OnConnecting(ConnectionInfo info)
        {
            base.OnConnecting(info);
        }

        public override void OnConnected(ConnectionInfo info)
        {
            base.OnConnected(info);
            _connectedPending = true;
        }

        public override void OnDisconnected(ConnectionInfo info)
        {
            base.OnDisconnected(info);
            _disconnectedPending = true;
        }

        public override void OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            if (data == IntPtr.Zero || size <= 0) return;
            var buffer = new byte[size];
            Marshal.Copy(data, buffer, 0, size);
            _messages.Enqueue(new MessageEvent(buffer, channel));
        }

        public void DrainEvents(
            out bool connected,
            out bool disconnected,
            List<MessageEvent> outMessages)
        {
            connected = _connectedPending;
            _connectedPending = false;
            disconnected = _disconnectedPending;
            _disconnectedPending = false;
            while (_messages.Count > 0) outMessages.Add(_messages.Dequeue());
        }
    }
}
