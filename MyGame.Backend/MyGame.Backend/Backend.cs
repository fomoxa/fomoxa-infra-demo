using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using MyGame.Backend.Accounts;
using Fomoxa.Net.WebSockets;
using Fomoxa.Rpc;
using Fomoxa.Rpc.Net;
using Fomoxa.Rpc.WebSockets;

namespace MyGame.Backend
{
    public sealed class Backend : IDisposable
    {
        private readonly List<RpcServer> servers = new List<RpcServer>();
        private readonly DirectoryLink directory;
        private readonly NakamaLink nakama;
        private Metrics? metrics;

        private Backend(DirectoryLink directory, NakamaLink nakama)
        {
            this.directory = directory;
            this.nakama = nakama;
        }

        public IPEndPoint? PlayersTcp { get; private set; }

        public IPEndPoint? PlayersWebSocket { get; private set; }

        public IPEndPoint? PodsTcp { get; private set; }

        public static Backend Start(BackendSettings settings)
        {
            NakamaLink nakama = string.IsNullOrEmpty(settings.NakamaUrl)
                ? null!
                : new NakamaLink(settings.NakamaUrl, settings.NakamaServerKey, settings.NakamaHttpKey);
            var backend = new Backend(new DirectoryLink(settings.DirectoryAddress, settings.DirectoryKey), nakama);
            if (nakama != null)
            {
                Console.WriteLine($"[Nakama] config {settings.NakamaUrl}");
                _ = Task.Run(() => CheckNakama(nakama));
            }

            try
            {
                backend.Listen(settings);
                return backend;
            }
            catch
            {
                backend.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            foreach (RpcServer server in servers)
            {
                server.Dispose();
            }

            servers.Clear();
            directory.Dispose();
            nakama?.Dispose();
            metrics?.Dispose();
        }

        private void Listen(BackendSettings settings)
        {
            var schema = Generated.NetSchema.Build();
            var sessions = new PlayerSessions();
            var stats = new RoomStats();
            var online = new OnlinePlayers();
            IKeyValueStore kv = nakama != null
                ? new NakamaKv(settings.NakamaUrl, settings.NakamaHttpKey)
                : (string.IsNullOrEmpty(settings.DataFile) ? new MemoryKv() : new FileKv(settings.DataFile));
            var accounts = new AccountService(kv);
            var accountAuth = new AccountAuth(accounts);
            var core = new LobbyCore(accounts, online, accountAuth);
            var metrics = new Metrics();
            metrics.Describe("logins_total", "Logins, registrations and recoveries by result");
            metrics.Describe("joins_total", "Successful room join requests");
            metrics.Describe("score_reports_total", "Scoreboard reports received from pods");
            metrics.Gauge("online_players", "Players online (seen in the last 20 seconds)", () => online.Snapshot().Players.Count);
            metrics.Gauge("rooms_reported", "Rooms reported by pods", () => stats.Current().Count);
            metrics.Gauge("room_players", "Players in all rooms reported by pods", () => stats.Current().Sum(r => (double)r.Players));
            accountAuth.Metrics = metrics;
            core.Metrics = metrics;
            this.metrics = metrics;
            metrics.Serve(settings.MetricsListen);
            Registry players = new LobbyServer(new Lobby(directory, nakama!, sessions, stats, online, core)).Registry().Authenticate(new Players(nakama!, sessions, accountAuth)).Build();
            if (!string.IsNullOrEmpty(settings.PlayersTcp))
            {
                RpcServer server = Started(RpcServer.Bind(settings.PlayersTcp, schema, players));
                PlayersTcp = server.LocalEndPoint;
            }

            if (!string.IsNullOrEmpty(settings.PlayersWebSocket))
            {
                WebSocketReadiness.Register();
                var listener = new WebSocketListener(EndPoint(settings.PlayersWebSocket), new WebSocketSettings());
                PlayersWebSocket = listener.LocalEndPoint;
                Started(RpcServer.Listen(listener, schema, players));
            }

            if (!string.IsNullOrEmpty(settings.PodsTcp))
            {
                Registry pods = new PodGateServer(new PodGate(directory, stats, core)).Registry().Authenticate(new PodKeys(settings.PodKey)).Build();
                RpcServer server = Started(RpcServer.Bind(settings.PodsTcp, schema, pods));
                PodsTcp = server.LocalEndPoint;
            }
        }

        // Nakama can start after the backend, so the check repeats for about a minute.
        private static async Task CheckNakama(NakamaLink nakama)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    NakamaSession probe = await nakama.AuthenticateDevice("fomoxa-selftest-00001");
                    Console.WriteLine($"[Nakama] self test ok {probe.UserId}");
                    return;
                }
                catch (Exception problem) when (attempt < 30)
                {
                    if (attempt == 1)
                    {
                        Console.WriteLine($"[Nakama] not reachable yet, trying again: {problem.Message}");
                    }

                    await Task.Delay(2000);
                }
                catch (Exception problem)
                {
                    Console.WriteLine($"[Nakama] self test failed: {problem.GetType().Name} {problem.Message}");
                    return;
                }
            }
        }

        private RpcServer Started(RpcServer server)
        {
            servers.Add(server);
            return server.Serve();
        }

        private static IPEndPoint EndPoint(string address)
        {
            int colon = address.LastIndexOf(':');
            if (colon <= 0 || !ushort.TryParse(address.Substring(colon + 1), out ushort port))
            {
                throw new BackendSettingsException($"'{address}' is not host:port");
            }

            return new IPEndPoint(IPAddress.Parse(address.Substring(0, colon).Trim('[', ']')), port);
        }
    }
}
