using System.Collections.Generic;
using Fomoxa;

namespace MyGame.Backend.Models
{
    [Network]
    [Codec("rpc")]
    public class ListRoomsRequest
    {
    }

    [Network]
    [Codec("rpc")]
    public class RoomInfo
    {
        [Network("string")]
        [Codec("rpc")]
        public string RoomKey { get; set; } = "";

        /// <summary>Players waiting in the queue of this room or already matched into it.</summary>
        [Network("u32")]
        [Codec("rpc")]
        public uint Players { get; set; }

        [Network("u32")]
        [Codec("rpc")]
        public uint Capacity { get; set; }

        /// <summary>"open" (empty), "waiting" (someone is waiting to be matched), "full" (the pair is complete).</summary>
        [Network("string")]
        [Codec("rpc")]
        public string State { get; set; } = "";
    }

    [Network]
    [Codec("rpc")]
    public class RoomList
    {
        [Network("Array<RoomInfo>")]
        [Codec("rpc")]
        public List<RoomInfo> Rooms { get; set; } = new List<RoomInfo>();
    }

    /// <summary>A pod reports to the backend: the players connected to one of its rooms, and the room's capacity.</summary>
    [Network]
    [Codec("rpc")]
    public class RoomReport
    {
        [Network("string")]
        [Codec("rpc")]
        public string RoomKey { get; set; } = "";

        [Network("u32")]
        [Codec("rpc")]
        public uint Players { get; set; }

        [Network("u32")]
        [Codec("rpc")]
        public uint Capacity { get; set; }
    }

    /// <summary>The client says "I am online" (with its current room, empty in the lobby) and asks for the list of online players.</summary>
    [Network]
    [Codec("rpc")]
    public class PresenceRequest
    {
        [Network("string")]
        [Codec("rpc")]
        public string Room { get; set; } = "";
    }

    [Network]
    [Codec("rpc")]
    public class OnlinePlayer
    {
        [Network("string")]
        [Codec("rpc")]
        public string Name { get; set; } = "";

        /// <summary>Room being played; empty = in the lobby.</summary>
        [Network("string")]
        [Codec("rpc")]
        public string Room { get; set; } = "";
    }

    [Network]
    [Codec("rpc")]
    public class OnlineList
    {
        [Network("Array<OnlinePlayer>")]
        [Codec("rpc")]
        public List<OnlinePlayer> Players { get; set; } = new List<OnlinePlayer>();
    }
}
