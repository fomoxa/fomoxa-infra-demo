using System;
using Fomoxa;

namespace MyGame.Backend.Models
{
    [Network]
    [Codec("rpc")]
    public class PlayerLogin
    {
        [Network("string")]
        [Codec("rpc")]
        public string Player { get; set; } = "";

        [Network("string")]
        [Codec("rpc")]
        public string DeviceId { get; set; } = "";

        [Network("bytes")]
        [Codec("rpc")]
        public byte[] Secret { get; set; } = Array.Empty<byte>();

        /// <summary>"login" | "register" | "recover"; empty = the older style (DeviceId, or only a name).</summary>
        [Network("string")]
        [Codec("rpc")]
        public string Mode { get; set; } = "";

        /// <summary>Recovery code (only used when Mode = "recover"; Secret is then the NEW password).</summary>
        [Network("bytes")]
        [Codec("rpc")]
        public byte[] Recovery { get; set; } = Array.Empty<byte>();
    }

    [Network]
    [Codec("rpc")]
    public class PlayerWelcome
    {
        [Network("string")]
        [Codec("rpc")]
        public string Player { get; set; } = "";

        /// <summary>New recovery code, present only right after a registration or a recovery; shown exactly once.</summary>
        [Network("string")]
        [Codec("rpc")]
        public string RecoveryCode { get; set; } = "";
    }

    [Network]
    [Codec("rpc")]
    public class JoinRoomRequest
    {
        [Network("string")]
        [Codec("rpc")]
        public string RoomKey { get; set; } = "";

        [Network("string")]
        [Codec("rpc")]
        public string Version { get; set; } = "";
    }

    [Network]
    [Codec("rpc")]
    public class RoomTicket
    {
        [Network("string")]
        [Codec("rpc")]
        public string Address { get; set; } = "";

        [Network("u16")]
        [Codec("rpc")]
        public ushort Port { get; set; }

        [Network("bytes")]
        [Codec("rpc")]
        public byte[] Connection { get; set; } = Array.Empty<byte>();

        [Network("string")]
        [Codec("rpc")]
        public string WebSocketUrl { get; set; } = "";
    }

    [Network]
    [Codec("rpc")]
    public class NoRoomForVersion
    {
        [Network("string")]
        [Codec("rpc")]
        public string Version { get; set; } = "";
    }
}
