using System;
using System.Threading.Tasks;
using Fomoxa.Net;
using Fomoxa.Net.Transports;
using Fomoxa.Networking;
using Fomoxa.Networking.Transports;
using Fomoxa.Rpc;
using Fomoxa.Rpc.Net;
using Fomoxa.Unity;
using Generated;
using MyGame.Backend;
using MyGame.Backend.Models;
using UnityEngine;

namespace MyGame.Network
{
    public sealed class RoomJoiner : MonoBehaviour
    {
        /// <summary>No longer used (NetworkManager is in the Game scene); kept so older scenes do not lose the reference.</summary>
        [HideInInspector] public NetworkManager manager;
        public NetworkTransport backendTransport;
        public string backendAddress = "127.0.0.1";
        public ushort backendPort = 9600;

        [Header("TLS (encrypts the client - backend connection)")]
        [Tooltip("Turn on when the backend is behind the TLS proxy (port 9643). Passwords use this connection, so turn it on outside your internal network.")]
        public bool useTls;
        [Tooltip("SHA-256 fingerprint of the certificate (hex). For self-signed certificates; leave empty for a certificate from a public CA.")]
        public string tlsPinSha256 = "";

        /// <summary>
        /// RoomJoiner survives scene changes (lobby and match): it keeps the login session and keeps reporting online during a match.
        /// </summary>
        public static RoomJoiner Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Returning to the lobby scene loads its own RoomJoiner again: drop the duplicate and keep the live one.
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private ITransportConnector connector;
        private TaskCompletionSource<ITransport> connecting;
        private RpcConnection connection;

        /// <summary>Current status, shown by the lobby (Launcher).</summary>
        public string Status { get; private set; } = "";
        public bool IsError { get; private set; }
        public bool Busy { get; private set; }

        /// <summary>Sets a normal (non-error) notice for the lobby, for example after leaving a room.</summary>
        public void SetNotice(string text) => SetStatus(text);

        public void ClearStatus()
        {
            if (!Busy)
            {
                SetStatus("");
            }
        }

        private void SetStatus(string text, bool error = false)
        {
            Status = text;
            IsError = error;
        }

        private void ApplyCommandLine(string[] args)
        {
            foreach (string arg in args)
            {
                if (arg.StartsWith("-backend:", StringComparison.Ordinal))
                {
                    string value = arg.Substring("-backend:".Length);
                    int colon = value.LastIndexOf(':');
                    if (colon > 0 && ushort.TryParse(value.Substring(colon + 1), out ushort port))
                    {
                        backendAddress = value.Substring(0, colon);
                        backendPort = port;
                    }
                }
                else if (arg == "-tls")
                {
                    useTls = true;
                }
                else if (arg.StartsWith("-tlspin:", StringComparison.Ordinal))
                {
                    useTls = true;
                    tlsPinSha256 = arg.Substring("-tlspin:".Length);
                }
            }
        }

        private ITransportFactory BackendFactory()
        {
            if (!useTls)
            {
                return backendTransport.CreateFactory();
            }

            var settings = new TlsSettings();
            if (!string.IsNullOrWhiteSpace(tlsPinSha256))
            {
                if (!PinnedCertificateCheck.IsValidPin(tlsPinSha256))
                {
                    throw new InvalidOperationException("tlsPinSha256 is not a hex SHA-256 (64 hex characters, ':' separators allowed)");
                }

                settings.CertificateCheck = new PinnedCertificateCheck(tlsPinSha256);
            }

            return new TcpTransportFactory(settings);
        }

        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-autojoin") >= 0)
            {
                string room = "arena:1";
                foreach (string arg in args)
                {
                    if (arg.StartsWith("-room:", StringComparison.Ordinal))
                    {
                        room = arg.Substring("-room:".Length);
                    }
                }

                _ = Join(PlayerName(args), room);
            }
        }

        private static string PlayerName(string[] args)
        {
            foreach (string arg in args)
            {
                if (arg.StartsWith("-name:", StringComparison.Ordinal))
                {
                    return arg.Substring("-name:".Length);
                }
            }

            return "player";
        }

        private static string DeviceId(string[] args, string player)
        {
            foreach (string arg in args)
            {
                if (arg.StartsWith("-device:", StringComparison.Ordinal))
                {
                    return arg.Substring("-device:".Length);
                }
            }

            return $"fomoxa-device-{player}";
        }

        /// <summary>Logged in to the backend (can list and join rooms).</summary>
        public bool LoggedIn => connection != null && loggedInAs != null;

        public string LoggedInAs => loggedInAs ?? "";

        /// <summary>Rooms from the latest RefreshRooms.</summary>
        public System.Collections.Generic.IReadOnlyList<RoomInfo> Rooms => rooms;

        /// <summary>Increases whenever the room list changes, so the UI knows it has to rebuild.</summary>
        public int RoomsVersion { get; private set; }

        /// <summary>Players online (from Lobby.Presence, refreshed every few seconds).</summary>
        public System.Collections.Generic.IReadOnlyList<OnlinePlayer> Online => online;

        public int OnlineVersion { get; private set; }

        private readonly System.Collections.Generic.List<OnlinePlayer> online = new System.Collections.Generic.List<OnlinePlayer>();
        private string currentRoom = "";
        private float nextPoll;
        private bool polling;
        private string roomsSignature = "";
        private string onlineSignature = "";
        private const float PollSeconds = 5f;

        /// <summary>The client left the room (called by Launcher): back to the lobby.</summary>
        public void LeftRoom()
        {
            currentRoom = "";
            board.Clear();
            boardSignature = "";
            BoardVersion++;
        }

        /// <summary>Your own profile (highest step, number of matches).</summary>
        public PlayerProfile Profile { get; private set; }

        public int ProfileVersion { get; private set; }

        /// <summary>Friends, friend requests and room invites.</summary>
        public SocialState Social { get; private set; }

        public int SocialVersion { get; private set; }

        /// <summary>Scoreboard of the room being played.</summary>
        public System.Collections.Generic.IReadOnlyList<ScoreEntry> Board => board;

        public int BoardVersion { get; private set; }

        public string CurrentRoom => currentRoom;

        private readonly System.Collections.Generic.List<ScoreEntry> board = new System.Collections.Generic.List<ScoreEntry>();
        private string socialSignature = "";
        private string profileSignature = "";
        private string boardSignature = "";
        private float nextBoard;
        private bool boardPolling;
        private string loggedInAs;
        private readonly System.Collections.Generic.List<RoomInfo> rooms = new System.Collections.Generic.List<RoomInfo>();

        /// <summary>Recovery code that was just issued (after a registration or a recovery). Shown once: call <see cref="AcknowledgeRecoveryCode"/> when the player has saved it.</summary>
        public string NewRecoveryCode { get; private set; } = "";

        public void AcknowledgeRecoveryCode() => NewRecoveryCode = "";

        public Task Login(string player, string password) => Authenticate(player, password, "login", "", "");

        /// <summary>Creates an account (the name must be free). On success <see cref="NewRecoveryCode"/> holds the recovery code.</summary>
        public Task Register(string player, string password) => Authenticate(player, password, "register", "", "");

        /// <summary>Resets the password with the recovery code; on success there is a NEW recovery code.</summary>
        public Task Recover(string player, string recoveryCode, string newPassword) => Authenticate(player, newPassword, "recover", recoveryCode, "");

        private async Task Authenticate(string player, string password, string mode, string recovery, string _)
        {
            if (Busy)
            {
                return;
            }

            Busy = true;
            try
            {
                await LoginCore(player, password, mode, recovery);
                if (mode != "login")
                {
                    ActionResult taken = await new LobbyClient(connection).TakeRecoveryCodeAsync(new RecoveryCodeRequest(), CallOptions.Within(TimeSpan.FromSeconds(10)));
                    NewRecoveryCode = taken.Ok ? taken.Message : "";
                }

                await RefreshRoomsCore();
                await PresenceCore();
                await SocialCore();
                await ProfileCore();
                nextPoll = Time.unscaledTime + PollSeconds;
            }
            catch (Exception error)
            {
                Fail(error);
            }
            finally
            {
                Busy = false;
            }
        }

        public void Logout()
        {
            if (Busy)
            {
                return;
            }

            connection?.Dispose();
            connection = null;
            loggedInAs = null;
            currentRoom = "";
            rooms.Clear();
            online.Clear();
            roomsSignature = "";
            onlineSignature = "";
            socialSignature = "";
            profileSignature = "";
            boardSignature = "";
            Social = null;
            Profile = null;
            board.Clear();
            NewRecoveryCode = "";
            RoomsVersion++;
            OnlineVersion++;
            SocialVersion++;
            ProfileVersion++;
            BoardVersion++;
            SetStatus("Logged out");
        }

        public async Task RefreshRooms()
        {
            if (Busy)
            {
                return;
            }

            Busy = true;
            try
            {
                await RefreshRoomsCore();
            }
            catch (Exception error)
            {
                Fail(error);
            }
            finally
            {
                Busy = false;
            }
        }

        /// <summary>Joins a room when already logged in (used by the lobby).</summary>
        public async Task JoinRoom(string roomKey)
        {
            if (Busy)
            {
                return;
            }

            if (!LoggedIn)
            {
                SetStatus("Log in first", true);
                return;
            }

            Busy = true;
            try
            {
                await JoinCore(roomKey);
            }
            catch (Exception error)
            {
                Fail(error);
            }
            finally
            {
                Busy = false;
            }
        }

        /// <summary>Logs in without a password (through DeviceId) and joins a room. Used by -autojoin and the test scripts.</summary>
        public async Task Join(string player, string roomKey)
        {
            if (Busy)
            {
                return;
            }

            player = (player ?? "").Trim();
            if (player.Length == 0)
            {
                SetStatus("Enter a player name", true);
                return;
            }

            Busy = true;
            try
            {
                await LoginCore(player, "", "", "");
                await JoinCore(roomKey);
            }
            catch (Exception error)
            {
                Fail(error);
            }
            finally
            {
                Busy = false;
            }
        }

        private async Task LoginCore(string player, string password, string mode, string recovery)
        {
            player = (player ?? "").Trim();
            if (player.Length == 0)
            {
                throw new InvalidOperationException("Enter a player name");
            }

            // Drop the old connection (switching accounts or logging in again).
            connection?.Dispose();
            connection = null;
            loggedInAs = null;

            ApplyCommandLine(Environment.GetCommandLineArgs());
            connecting = new TaskCompletionSource<ITransport>();
            SetStatus($"Connecting to the backend {backendAddress}:{backendPort}...");
            Debug.Log($"[Join] connecting to {backendAddress}:{backendPort}");
            connector = BackendFactory().CreateConnector(backendAddress, backendPort);
            ITransport transport = await connecting.Task;

            string[] args = Environment.GetCommandLineArgs();
            var login = new PlayerLogin { Player = player, DeviceId = DeviceId(args, player), Mode = mode };
            if (!string.IsNullOrEmpty(password))
            {
                login.Secret = System.Text.Encoding.UTF8.GetBytes(password);
            }

            if (!string.IsNullOrEmpty(recovery))
            {
                login.Recovery = System.Text.Encoding.UTF8.GetBytes(recovery);
            }

            var options = new ConnectOptions
            {
                Credential = Credential.Of(PlayersMethods.Login, login),
            };

            SetStatus($"Logging in as '{player}'...");
            connection = RpcConnection.Driven(transport, NetSchema.Build(), LobbyClient.Declare(PlayersClient.Registry()).Build(), options);
            await connection.Opened;
            loggedInAs = player;
            SetStatus($"Logged in: {player}");
            Debug.Log($"[Join] logged in as {player}");
        }

        private async Task RefreshRoomsCore()
        {
            RoomList list = await new LobbyClient(connection).ListRoomsAsync(new ListRoomsRequest(), CallOptions.Within(TimeSpan.FromSeconds(10)));
            string signature = string.Join(";", System.Linq.Enumerable.Select(list.Rooms, r => $"{r.RoomKey}|{r.Players}|{r.Capacity}|{r.State}"));
            if (signature != roomsSignature)
            {
                roomsSignature = signature;
                rooms.Clear();
                rooms.AddRange(list.Rooms);
                RoomsVersion++;
                Debug.Log($"[Lobby] {rooms.Count} rooms");
            }
        }

        private async Task SocialCore()
        {
            SocialState state = await new LobbyClient(connection).SocialAsync(new SocialRequest(), CallOptions.Within(TimeSpan.FromSeconds(10)));
            string signature = string.Join(";", System.Linq.Enumerable.Select(state.Friends, f => $"{f.Name}|{f.Online}|{f.Room}|{f.BestSteps}"))
                + "#" + string.Join(",", state.Incoming) + "#" + string.Join(",", state.Outgoing)
                + "#" + string.Join(";", System.Linq.Enumerable.Select(state.Invites, i => $"{i.From}|{i.Room}"));
            if (signature != socialSignature)
            {
                socialSignature = signature;
                Social = state;
                SocialVersion++;
            }
        }

        private async Task ProfileCore()
        {
            PlayerProfile profile = await new LobbyClient(connection).GetProfileAsync(new ProfileRequest(), CallOptions.Within(TimeSpan.FromSeconds(10)));
            string signature = $"{profile.Name}|{profile.BestSteps}|{profile.Matches}";
            if (signature != profileSignature)
            {
                profileSignature = signature;
                Profile = profile;
                ProfileVersion++;
            }
        }

        private async Task BoardCore()
        {
            ScoreboardState state = await new LobbyClient(connection).ScoreboardAsync(
                new ScoreboardRequest { Room = currentRoom }, CallOptions.Within(TimeSpan.FromSeconds(5)));
            string signature = string.Join(";", System.Linq.Enumerable.Select(state.Entries, e => $"{e.Name}|{e.Steps}|{e.Best}"));
            if (signature != boardSignature)
            {
                boardSignature = signature;
                board.Clear();
                board.AddRange(state.Entries);
                BoardVersion++;
            }
        }

        private async Task PollBoard()
        {
            boardPolling = true;
            try
            {
                await BoardCore();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Board] {error.Message}");
            }
            finally
            {
                boardPolling = false;
            }
        }

        // ---------------------------------------------------------------- account and friend actions

        public async Task ChangePassword(string oldPassword, string newPassword) =>
            await Act(async () =>
            {
                ActionResult result = await new LobbyClient(connection).ChangePasswordAsync(
                    new ChangePasswordRequest { OldPassword = oldPassword, NewPassword = newPassword }, CallOptions.Within(TimeSpan.FromSeconds(15)));
                SetStatus(result.Ok ? "Password changed" : result.Message, !result.Ok);
            });

        /// <summary>action: request | accept | decline | remove | dismiss-invite.</summary>
        public async Task FriendAction(string action, string target) =>
            await Act(async () =>
            {
                ActionResult result = await new LobbyClient(connection).FriendActionAsync(
                    new FriendActionRequest { Action = action, Target = target }, CallOptions.Within(TimeSpan.FromSeconds(10)));
                if (!string.IsNullOrEmpty(result.Message))
                {
                    SetStatus(result.Message, !result.Ok);
                }

                await SocialCore();
            });

        public async Task Invite(string friend) =>
            await Act(async () =>
            {
                ActionResult result = await new LobbyClient(connection).InviteAsync(
                    new InviteRequest { To = friend, Room = currentRoom }, CallOptions.Within(TimeSpan.FromSeconds(10)));
                SetStatus(result.Ok ? $"Invited {friend} to {currentRoom}" : result.Message, !result.Ok);
            });

        private async Task Act(Func<Task> action)
        {
            if (!LoggedIn)
            {
                return;
            }

            try
            {
                await action();
            }
            catch (Exception error)
            {
                Fail(error);
            }
        }

        private async Task PresenceCore()
        {
            OnlineList list = await new LobbyClient(connection).PresenceAsync(
                new PresenceRequest { Room = currentRoom }, CallOptions.Within(TimeSpan.FromSeconds(10)));
            string signature = string.Join(";", System.Linq.Enumerable.Select(list.Players, p => $"{p.Name}|{p.Room}"));
            if (signature != onlineSignature)
            {
                onlineSignature = signature;
                online.Clear();
                online.AddRange(list.Players);
                OnlineVersion++;
            }
        }

        /// <summary>Every few seconds: report "still online" and get the online list; in the lobby, refresh the room list as well.</summary>
        private async Task PollOnce()
        {
            polling = true;
            try
            {
                await PresenceCore();
                await SocialCore();
                if (!Busy && currentRoom.Length == 0)
                {
                    await RefreshRoomsCore();
                    await ProfileCore();
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Lobby] poll error: {error.Message}");
                if (connection == null || !connection.IsOpen)
                {
                    loggedInAs = null;
                    SetStatus("Lost the connection to the backend, log in again", true);
                }
            }
            finally
            {
                polling = false;
            }
        }

        private async Task JoinCore(string roomKey)
        {
            SetStatus(roomKey == "auto"
                ? "Finding a match (waiting for another player, up to 15 seconds)..."
                : $"Joining room {roomKey} (needs 2 players in the same room)...");

            RoomTicket ticket = await JoinWithRetry(new LobbyClient(connection), new JoinRoomRequest
            {
                RoomKey = roomKey,
                Version = Application.version,
            });
            currentRoom = roomKey;
            Debug.Log($"[Join] room {roomKey} -> {ticket.Address}:{ticket.Port}, grant {ticket.Connection.Length} bytes");
            SetStatus($"Got the ticket for room {roomKey}. Loading the match...");
            // The match scene loads only once the ticket is here; the Launcher in that scene connects to the pod.
            MatchSession.Begin(roomKey, ticket);
        }

        private void Fail(Exception error)
        {
            // The login was rejected: show the backend's own message (wrong password, name taken, wrong recovery code...).
            if (error is ConnectException rejected && rejected.Status != null)
            {
                Debug.LogWarning($"[Join] rejected: {rejected.Status}");
                SetStatus(rejected.Status.Message, true);
                loggedInAs = null;
                return;
            }

            if (error is RpcException failed)
            {
                if (failed.Status.Details is NoRoomForVersion missing)
                {
                    Debug.LogWarning($"[Join] no pod runs version {missing.Version}");
                    SetStatus($"No game server runs version {missing.Version}", true);
                }
                else
                {
                    Debug.LogError($"[Join] failed: {failed.Status}");
                    SetStatus(failed.Status.Code == StatusCode.Unauthenticated
                        ? $"Login failed: {failed.Status.Message}"
                        : $"Failed: {failed.Status.Message}", true);
                    if (failed.Status.Code == StatusCode.Unauthenticated)
                    {
                        loggedInAs = null;
                    }
                }
            }
            else
            {
                Debug.LogError($"[Join] error: {error.Message}");
                SetStatus($"Error: {error.Message}", true);
                // Connection error: treat it as logged out so that the user logs in again.
                if (connection == null)
                {
                    loggedInAs = null;
                }
            }
        }

        private static readonly TimeSpan MatchBudget = TimeSpan.FromSeconds(30);

        private static async Task<RoomTicket> JoinWithRetry(LobbyClient lobby, JoinRoomRequest request)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return await lobby.JoinRoomAsync(request, CallOptions.Within(MatchBudget));
                }
                catch (RpcException failed) when (failed.Status.Code == StatusCode.Unavailable && attempt < 3)
                {
                    Debug.Log($"[Join] {failed.Status.Message} (retry {attempt})");
                }
            }
        }

        private void Update()
        {
            if (connector != null)
            {
                ConnectStatus status = connector.Poll(out ITransport transport);
                if (status == ConnectStatus.Connected)
                {
                    connector.Dispose();
                    connector = null;
                    connecting.SetResult(transport);
                }
                else if (status != ConnectStatus.Pending)
                {
                    string detail = status == ConnectStatus.TlsRejected && connector is ITlsRejection rejection
                        ? $" ({rejection.TlsRejection})"
                        : "";
                    connector.Dispose();
                    connector = null;
                    connecting.SetException(new InvalidOperationException($"cannot connect to the backend: {status}{detail}"));
                }
            }

            connection?.Tick(MonotonicClock.Now);

            if (LoggedIn && currentRoom.Length > 0 && !boardPolling && Time.unscaledTime >= nextBoard)
            {
                nextBoard = Time.unscaledTime + 1.5f;
                _ = PollBoard();
            }

            if (LoggedIn && !polling && Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + PollSeconds;
                _ = PollOnce();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            else
            {
                return;
            }

            connector?.Dispose();
            connection?.Dispose();
        }
    }
}
