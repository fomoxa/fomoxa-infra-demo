using MyGame.Backend.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MyGame.Network
{
    /// <summary>
    /// The bridge between the lobby scene (Lobby) and the match scene (Game): the lobby logs in, picks a room, gets a ticket, then calls
    /// <see cref="Begin"/>; the Game scene loads only AFTER the ticket arrived, and <see cref="Launcher"/> takes it and connects to the pod.
    /// </summary>
    public static class MatchSession
    {
        public const string LobbyScene = "Lobby";
        public const string GameScene = "Game";

        private static RoomTicket pending;

        /// <summary>Room being played (or just chosen).</summary>
        public static string Room { get; private set; } = "";

        /// <summary>In a match opened from the lobby (as opposed to running Host or a pod directly).</summary>
        public static bool FromLobby { get; private set; }

        public static void Begin(string room, RoomTicket ticket)
        {
            Room = room;
            pending = ticket;
            FromLobby = true;
            SceneManager.LoadSceneAsync(GameScene);
        }

        public static bool TryTake(out RoomTicket ticket)
        {
            ticket = pending;
            pending = null;
            return ticket != null;
        }

        /// <summary>Leaves the match and reloads the lobby scene; the notice is shown in the lobby.</summary>
        public static void ReturnToLobby(string notice)
        {
            if (!FromLobby)
            {
                return;
            }

            FromLobby = false;
            Room = "";
            pending = null;

            RoomJoiner joiner = RoomJoiner.Instance;
            if (joiner != null)
            {
                joiner.LeftRoom();
                joiner.SetNotice(notice);
                _ = joiner.RefreshRooms();
            }

            SceneManager.LoadSceneAsync(LobbyScene);
        }
    }
}
