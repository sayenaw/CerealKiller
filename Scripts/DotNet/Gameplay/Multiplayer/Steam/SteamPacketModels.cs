using Godot;
using System;
using System.Buffers.Binary;
using Steamworks;
using Steamworks.Data;

namespace Gameplay.Multiplayer.Steam
{
    public enum SteamFrameKind : byte
    {
        Invalid = 0,
        ClientHello = 0x01,
        ServerAck = 0x02,
        GodotData = 0x03
    }

    /// <summary>
    /// Framed wire codec so ALL Godot RPCs, channels, and transfer modes ride cleanly over
    /// SteamNetworkingSockets lane 0 (avoids InvalidParam errors when ConfigureConnectionLanes isn't set).
    /// </summary>
    public static class SteamWireCodec
    {
        private const byte TagS = (byte)'S';
        private const byte TagT = (byte)'T';
        private const byte TagM = (byte)'M';
        public const int ControlLength = 8;
        public const int DataHeaderLength = 3;

        public static byte[] EncodeClientHello(int clientPeerId)
        {
            var bytes = new byte[ControlLength];
            bytes[0] = (byte)SteamFrameKind.ClientHello;
            bytes[1] = TagS;
            bytes[2] = TagT;
            bytes[3] = TagM;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), clientPeerId);
            return bytes;
        }

        public static byte[] EncodeServerAck(int hostPeerId)
        {
            var bytes = new byte[ControlLength];
            bytes[0] = (byte)SteamFrameKind.ServerAck;
            bytes[1] = TagS;
            bytes[2] = TagT;
            bytes[3] = TagM;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4, 4), hostPeerId);
            return bytes;
        }

        public static byte[] EncodeData(int channel, MultiplayerPeer.TransferModeEnum mode, byte[] payload)
        {
            int len = payload?.Length ?? 0;
            var bytes = new byte[DataHeaderLength + len];
            bytes[0] = (byte)SteamFrameKind.GodotData;
            bytes[1] = (byte)Math.Clamp(channel, 0, 255);
            bytes[2] = (byte)mode;
            if (len > 0)
            {
                Buffer.BlockCopy(payload, 0, bytes, DataHeaderLength, len);
            }
            return bytes;
        }

        public static bool TryDecodeControl(byte[] data, out SteamFrameKind kind, out int peerId)
        {
            kind = SteamFrameKind.Invalid;
            peerId = 0;
            if (data == null || data.Length != ControlLength) return false;
            if (data[1] != TagS || data[2] != TagT || data[3] != TagM) return false;
            byte k = data[0];
            if (k != (byte)SteamFrameKind.ClientHello && k != (byte)SteamFrameKind.ServerAck) return false;
            kind = (SteamFrameKind)k;
            peerId = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4));
            return peerId > 0;
        }

        public static bool TryDecodeData(byte[] data, out int channel, out MultiplayerPeer.TransferModeEnum mode, out byte[] payload)
        {
            channel = 0;
            mode = MultiplayerPeer.TransferModeEnum.Reliable;
            payload = Array.Empty<byte>();
            if (data == null || data.Length < DataHeaderLength) return false;
            if (data[0] != (byte)SteamFrameKind.GodotData) return false;

            channel = data[1];
            byte rawMode = data[2];
            mode = rawMode <= (byte)MultiplayerPeer.TransferModeEnum.Reliable
                ? (MultiplayerPeer.TransferModeEnum)rawMode
                : MultiplayerPeer.TransferModeEnum.Reliable;

            int payloadLen = data.Length - DataHeaderLength;
            if (payloadLen > 0)
            {
                payload = new byte[payloadLen];
                Buffer.BlockCopy(data, DataHeaderLength, payload, 0, payloadLen);
            }
            return true;
        }
    }

    public static class SteamTransferHelper
    {
        public static SendType ToSteamSendType(MultiplayerPeer.TransferModeEnum mode)
        {
            return mode == MultiplayerPeer.TransferModeEnum.Reliable
                ? (SendType.Reliable | SendType.NoNagle)
                : (SendType.Unreliable | SendType.NoNagle);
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

        public Result Send(byte[] framedData, SendType sendType)
        {
            if (framedData == null || framedData.Length == 0) return Result.InvalidParam;
            // Always send over Steam lane 0; Godot's channel & mode are encoded in the SteamWireCodec header!
            Result res = Connection.SendMessage(framedData, 0, framedData.Length, sendType, 0);
            if (res != Result.OK)
            {
                GD.PushWarning($"[SteamConnection] SendMessage failed ({res}) to peer={PeerId} steamId={RemoteSteamId} bytes={framedData.Length}.");
            }
            return res;
        }

        public void Flush()
        {
            try
            {
                Connection.Flush();
            }
            catch { }
        }

        public void Close(int reason = 0, string debug = "Closed")
        {
            Connection.Close(false, reason, debug);
        }
    }
}
