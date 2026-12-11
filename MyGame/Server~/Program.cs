using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fomoxa.Networking;
using Fomoxa.Networking.Sessions;
using Fomoxa.Rpc.Directory;
using Generated;
using MyGame.Network;

namespace MyGame.Server
{
    /// <summary>
    /// Game server dạng console: thay cho MyGame.exe -pod, chạy được trong container
    /// mà không cần Unity. Bước 1 của P5 chỉ làm phần này chạy local; Agones thêm sau.
    /// </summary>
    public static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            PodConfig config;
            try
            {
                config = PodConfig.Read(Environment.GetCommandLineArgs());
            }
            catch (PodConfigException problem)
            {
                Console.Error.WriteLine($"server: {problem.Message}");
                return 1;
            }

            var registry = new FomoxaRegistry();
            FomoxaAdapters.RegisterAll(registry);

            var clock = Stopwatch.StartNew();
            var transport = new PodTransport(registry) { BehindGateway = config.BehindGateway };

            using var agones = await AgonesLifecycle.StartAsync(config.Agones);

            ServerRunnerOptions options = ServerRunnerOptions.Parse(args);
            options.Registry = registry;
            options.Settings = new NetworkSettings
            {
                TickRate = 30,
                MaxTicksPerFrame = 3,
                InputBuffer = 2,
                LogSendDropped = false,
                LogReceiveDropped = false,
            };
            options.Transport = transport;
            options.Listen = false;
            options.StopOnSignal = false;
            var runner = new ServerRunner(options);
            NetworkManager manager = runner.NetworkManager;
            ServerManager server = manager.ServerManager;
            manager.Prefabs.Register(
                FomoxaPrefabs.PlayerId,
                FomoxaPrefabs.PlayerFingerprint,
                () => new NetworkBehaviour[] { new NetworkTransform(), new Player() });

            int slot = 0;
            var authenticator = new PodAuthenticator();
            server.Authenticator = authenticator;
            var players = new Dictionary<ulong, Player>();
            var scoreGate = new object();
            IReadOnlyList<(string Player, uint Steps)> scoreSnapshot = Array.Empty<(string, uint)>();
            server.OnRemoteConnectionState += connection =>
            {
                if (connection.State == ConnectionState.Started)
                {
                    agones.OnPlayerConnected(connection.PeerId);
                    Vector3 spawnAt = new Vector3(0f, 1f, 0f) + SpawnOffset();
                    NetworkObject spawned = manager.Prefabs.Take(FomoxaPrefabs.PlayerId, spawnAt, Quaternion.Identity);
                    server.Spawn(spawned, connection.PeerId);
                    lock (scoreGate)
                    {
                        players[connection.PeerId] = spawned.GetBehaviour<Player>();
                    }

                    Console.WriteLine($"[Pod] peer {connection.PeerId}: Started -> spawn at {spawnAt}");
                    return;
                }

                if (connection.State == ConnectionState.Stopped)
                {
                    agones.OnPlayerDisconnected(connection.PeerId);
                    lock (scoreGate)
                    {
                        players.Remove(connection.PeerId);
                    }

                    authenticator.Forget(connection.PeerId);
                }

                Console.WriteLine($"[Pod] peer {connection.PeerId}: {connection.State} {connection.Reason}");
            };

            Vector3 SpawnOffset()
            {
                slot = (slot + 1) % 8;
                float angle = slot * MathF.PI * 2f / 8f;
                return new Vector3(MathF.Sin(angle) * 3f, 0f, MathF.Cos(angle) * 3f);
            }

            using var stopping = new ManualResetEventSlim();

            void Shutdown()
            {
                stopping.Set();
                runner.Stop();
            }

            using var pod = new DirectoryPod(server, manager.TimeManager, new DirectoryPodSettings
            {
                DirectoryAddress = config.DirectoryHost,
                DirectoryPort = config.DirectoryPort,
                Key = File.ReadAllBytes(config.KeyFile),
                Address = config.PodAddress,
                Port = config.Port,
                Target = config.PodName,
                Version = config.Version,
                Region = config.Region,
                MaxPlayers = config.MaxPlayers,
            });

            using var backendReporter = BackendReporter.StartIfConfigured(
                config,
                () => pod.Rooms,
                () => server.PeerCount,
                () => scoreSnapshot);

            bool draining = false;

            using var metrics = new MyGame.Backend.Metrics("fomoxa_pod");
            metrics.Gauge("players", "Số người chơi đang kết nối vào pod", () => server.PeerCount);
            metrics.Gauge("rooms", "Số phòng pod đang giữ", () => pod.Rooms.Count);
            metrics.Gauge("draining", "1 nếu pod đang drain", () => draining ? 1 : 0);
            metrics.Gauge("registered", "1 nếu pod đã đăng ký với directory", () => pod.IsRegistered ? 1 : 0);
            metrics.Gauge("best_steps", "Số bậc cao nhất của người chơi đang trên pod", () =>
            {
                lock (scoreGate)
                {
                    uint best = 0;
                    foreach (Player player in players.Values)
                    {
                        best = System.Math.Max(best, (uint)player.Steps);
                    }

                    return best;
                }
            });
            metrics.Gauge("uptime_seconds", "Thời gian pod đã chạy", () => clock.Elapsed.TotalSeconds);
            metrics.Serve(config.MetricsListen);

            // SIGTERM/SIGINT lần 1: xin directory drain (ngừng nhận room mới) rồi chờ hết người chơi.
            // Lần 2, hoặc khi chưa đăng ký directory, hoặc directory báo lỗi: thoát ngay.
            // Hết hạn drain_seconds thì OnDrainDeadline xử lý.
            bool drainRequested = false;
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);

            pod.OnRegistered += registration =>
            {
                Console.WriteLine($"[Pod] registered id={registration.PodId} changed={registration.ChangedPodId}");

                if (registration.ChangedPodId && server.State != ServerState.Stopped)
                {
                    Console.WriteLine("[Pod] ticket key changed, rebuilding listener");
                    server.StopConnection();
                }

                transport.Use(new ConnectTokens(registry, registration.TicketKey), config.PodName);

                if (server.State == ServerState.Stopped)
                {
                    server.StartConnection(config.Port);
                    Console.WriteLine($"[Pod] listening on udp {server.Port}");
                }

                if (config.ClaimOne)
                {
                    _ = AcquireFirstAvailable(config.Rooms);
                }
                else
                {
                    foreach (string room in config.Rooms)
                    {
                        _ = AcquireRoom(room);
                    }
                }
            };

            pod.OnDrain += deadline =>
            {
                draining = true;
                Console.WriteLine($"[Pod] draining until {deadline:O}");
            };

            pod.OnDrainDeadline += () =>
            {
                Console.WriteLine("[Pod] drain deadline reached");
                _ = agones.ShutdownAsync();
                Shutdown();
            };

            pod.OnError += error => Console.Error.WriteLine("[Pod] " + error);

            async Task AcquireFirstAvailable(IReadOnlyList<string> candidateRooms)
            {
                while (!draining && !stopping.IsSet)
                {
                    foreach (string candidate in candidateRooms)
                    {
                        if (draining || stopping.IsSet)
                        {
                            return;
                        }

                        try
                        {
                            await pod.AcquireRoom(candidate);
                            Console.WriteLine($"[Pod] claimed room from pool: {candidate}");
                            await agones.OnRoomAcquiredAsync(candidate);
                            return;
                        }
                        catch (Exception error)
                        {
                            Console.WriteLine($"[Pod] pool candidate {candidate} busy: {error.Message}");
                        }
                    }

                    // Tạm thời các room trong pool đều bận, thử lại sau 2 giây
                    try
                    {
                        await Task.Delay(2000);
                    }
                    catch
                    {
                        return;
                    }
                }
            }

            async Task AcquireRoom(string room)
            {
                if (draining)
                {
                    return;
                }

                try
                {
                    await pod.AcquireRoom(room);
                    Console.WriteLine($"[Pod] holds {room}");
                    await agones.OnRoomAcquiredAsync(room);
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine($"[Pod] acquire {room}: {error.Message}");
                }
            }

            pod.Start();
            Console.WriteLine(
                $"[Pod] registering {config.PodName} ({config.PodAddress}:{config.Port}, version {config.Version}) at {config.DirectoryHost}:{config.DirectoryPort}");

            double nextTrace = 0;
            double nextHealth = 0;
            double nextScores = 0;
            manager.TimeManager.OnTick += () =>
            {
                double now = clock.Elapsed.TotalSeconds;
                if (now >= nextScores)
                {
                    nextScores = now + 1;
                    var snapshot = new List<(string Player, uint Steps)>();
                    lock (scoreGate)
                    {
                        foreach (KeyValuePair<ulong, Player> entry in players)
                        {
                            snapshot.Add((authenticator.NameOf(entry.Key), (uint)entry.Value.Steps));
                        }
                    }

                    scoreSnapshot = snapshot;
                }

                if (now >= nextHealth)
                {
                    nextHealth = now + 2;
                    agones.Health();
                }

                if (config.Trace && now >= nextTrace)
                {
                    nextTrace = now + 2;
                    lock (scoreGate)
                    {
                        foreach (Player player in players.Values)
                        {
                            Vector3 position = player.NetworkObject.Position;
                            Console.WriteLine($"[Pos] id={player.NetworkObject.ObjectId} pos=({position.X:F2}, {position.Y:F2}, {position.Z:F2})");
                        }
                    }
                }

                if (drainRequested && server.PeerCount == 0)
                {
                    Console.WriteLine("[Pod] drain: no players left, exiting");
                    Shutdown();
                }
            };

            int exitCode = runner.Run();
            await agones.ShutdownAsync();
            Console.WriteLine("[Pod] stopped");
            return exitCode;

            void Stop(PosixSignalContext context)
            {
                context.Cancel = true;

                if (drainRequested || !pod.IsRegistered)
                {
                    Shutdown();
                    return;
                }

                drainRequested = true;
                draining = true;
                Console.WriteLine($"[Pod] {context.Signal}: requesting drain, waiting for players to leave (send the signal again to exit immediately)");
                pod.RequestDrain().ContinueWith(task =>
                {
                    if (task.IsFaulted || task.IsCanceled)
                    {
                        Console.Error.WriteLine($"[Pod] RequestDrain error: {task.Exception?.GetBaseException().Message}; exiting immediately");
                        Shutdown();
                    }
                });
            }
        }
    }
}
