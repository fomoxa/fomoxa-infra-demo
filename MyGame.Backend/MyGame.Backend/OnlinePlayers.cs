using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using MyGame.Backend.Models;

namespace MyGame.Backend
{
    /// <summary>
    /// Who is online: the client calls Lobby.Presence periodically (in a room too, because the backend connection stays open).
    /// A player with no signal for longer than <see cref="Timeout"/> counts as offline.
    /// </summary>
    public sealed class OnlinePlayers
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

        private readonly ConcurrentDictionary<string, (string Name, string Room, DateTime Seen)> players =
            new ConcurrentDictionary<string, (string, string, DateTime)>();

        public void Touch(string principal, string name, string room) =>
            players[principal] = (name, room ?? "", DateTime.UtcNow);

        /// <summary>Finds an online player by name (case-insensitive).</summary>
        public bool TryFind(string name, out string room)
        {
            foreach (var pair in players)
            {
                if (DateTime.UtcNow - pair.Value.Seen <= Timeout && string.Equals(pair.Value.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    room = pair.Value.Room;
                    return true;
                }
            }

            room = "";
            return false;
        }

        public OnlineList Snapshot()
        {
            DateTime now = DateTime.UtcNow;
            var list = new OnlineList();
            foreach (var pair in players.ToArray())
            {
                if (now - pair.Value.Seen > Timeout)
                {
                    players.TryRemove(pair.Key, out _);
                    continue;
                }

                list.Players.Add(new OnlinePlayer { Name = pair.Value.Name, Room = pair.Value.Room });
            }

            list.Players = list.Players.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return list;
        }
    }
}
