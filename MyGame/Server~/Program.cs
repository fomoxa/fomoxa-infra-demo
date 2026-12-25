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
    /// The game server as a console program: takes the place of MyGame.exe -pod and runs in a container
    /// without Unity, both on a local machine and under Agones.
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
            metrics.Gauge("players", "Players connected to the pod", () => server.PeerCount);
            metrics.Gauge("rooms", "Rooms held by the pod", () => pod.Rooms.Count);
            metrics.Gauge("draining", "1 while the pod is draining", () => draining ? 1 : 0);
            metrics.Gauge("registered", "1 when the pod is registered with the directory", () => pod.IsRegistered ? 1 : 0);
            metrics.Gauge("best_steps", "Highest step reached by a player on the pod", () =>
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
            metrics.Gauge("uptime_seconds", "Pod uptime in seconds", () => clock.Elapsed.TotalSeconds);
            metrics.Serve(config.MetricsListen);

            // First SIGTERM/SIGINT: ask the directory to drain (no new rooms), then wait for the players to leave.
            // Second one, or not registered with the directory, or the directory reports an error: exit at once.
            // When drain_seconds runs out, OnDrainDeadline handles it.
            bool drainRequested = false;
            int leaving = 0;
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
                _ = LeaveAsync();
            };

            // Without this the directory keeps giving out tickets for the rooms of a stopped pod until grace_seconds runs out.
            async Task ReleaseRoomsAsync()
            {
                foreach (string room in new List<string>(pod.Rooms))
                {
                    try
                    {
                        await pod.ReleaseRoom(room).WaitAsync(TimeSpan.FromSeconds(2));
                        Console.WriteLine($"[Pod] released {room}");
                    }
                    catch (Exception error)
                    {
                        Console.Error.WriteLine($"[Pod] release {room}: {error.Message}");
                    }
                }
            }

            async Task LeaveAsync()
            {
                if (Interlocked.Exchange(ref leaving, 1) == 1)
                {
                    return;
                }

                await ReleaseRoomsAsync();
                await agones.ShutdownAsync();
                Shutdown();
            }

            agones.OnEmptyTimeout = async () =>
            {
                draining = true;
                try
                {
                    await pod.RequestDrain().WaitAsync(TimeSpan.FromSeconds(2));
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine($"[Pod] RequestDrain error: {error.Message}");
                }

                await LeaveAsync();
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

                    // Every room of the pool is busy for now, try again in 2 seconds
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

                if (drainRequested && server.PeerCount == 0 && Volatile.Read(ref leaving) == 0)
                {
                    Console.WriteLine("[Pod] drain: no players left, exiting");
                    _ = LeaveAsync();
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
