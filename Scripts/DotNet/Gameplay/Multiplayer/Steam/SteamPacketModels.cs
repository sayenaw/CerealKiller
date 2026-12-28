using Godot;
using System;
using System.Buffers.Binary;
using Steamworks;
using Steamworks.Data;

namespace Gameplay.Multiplayer.Steam
{
    public static class SteamHandshakeCodec
    {
        public const uint Magic = 0x53544D50u; // "STMP"
        public const int PacketLength = 8;

        public static byte[] Encode(int peerId)
        {
            var bytes = new byte[PacketLength];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0, 4), Magic);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), peerId);
            return bytes;
        }

        public static bool TryDecode(byte[] data, out int peerId)
        {
            peerId = 0;
            if (data == null || data.Length != PacketLength) return false;
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0, 4));
            if (magic != Magic) return false;
            peerId = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4));
            return peerId > 0;
        }
    }

    public static class SteamTransferHelper
    {
        public static SendType ToSteamSendType(MultiplayerPeer.TransferModeEnum mode)
        {
            return mode == MultiplayerPeer.TransferModeEnum.Reliable
                ? SendType.Reliable
                : SendType.Unreliable;
        }
    }

    public sealed class SteamPacket
    {
        public byte[] Data { get; }
        public int SenderPeerId { get; }
        public int Channel { get; }
        public MultiplayerPeer.TransferModeEnum TransferMode { get; }

        public SteamPacket(byte[] data, int senderPeerId, int channel, MultiplayerPeer.TransferModeEnum transferMode)
        {
            Data = data;
            SenderPeerId = senderPeerId;
            Channel = channel;
            TransferMode = transferMode;
        }
    }

    public sealed class SteamConnection
    {
        public Connection Connection { get; }
        public uint ConnectionId => Connection.Id;
        public SteamId RemoteSteamId { get; }
        public int PeerId { get; set; }

        public SteamConnection(Connection connection, SteamId remoteSteamId, int peerId = 0)
        {
            Connection = connection;
            RemoteSteamId = remoteSteamId;
            PeerId = peerId;
        }

        public Result Send(byte[] data, SendType sendType, int channel = 0)
        {
            if (data == null || data.Length == 0) return Result.InvalidParam;
            ushort lane = (ushort)Math.Clamp(channel, 0, ushort.MaxValue);
            return Connection.SendMessage(data, 0, data.Length, sendType, lane);
        }

        public void Close(int reason = 0, string debug = "Closed")
        {
            Connection.Close(false, reason, debug);
        }
    }
}
