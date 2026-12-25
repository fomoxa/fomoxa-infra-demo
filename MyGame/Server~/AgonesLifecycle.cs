using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Agones;
using Grpc.Core;

namespace MyGame.Server
{
    /// <summary>
    /// Manages the pod's lifecycle with the Agones sidecar in Kubernetes (gRPC port 9357).
    /// Outside a cluster (local development) every method is a no-op.
    /// </summary>
    internal sealed class AgonesLifecycle : IDisposable
    {
        private readonly AgonesSDK agones;
        private readonly HashSet<ulong> activePlayers = new HashSet<ulong>();
        private readonly object stateLock = new object();
        private static readonly TimeSpan EmptyGrace = TimeSpan.FromSeconds(30);
        private CancellationTokenSource emptyTimer;
        private bool allocated;
        private bool shuttingDown;

        public bool Enabled => agones != null;

        /// <summary>Called when the room stayed empty for the whole grace period. It has to stop the pod.</summary>
        public Func<Task> OnEmptyTimeout { get; set; } = () => Task.CompletedTask;

        private AgonesLifecycle(AgonesSDK agones)
        {
            this.agones = agones;
        }

        public static async Task<AgonesLifecycle> StartAsync(bool enabled)
        {
            if (!enabled)
            {
                Console.WriteLine("[Agones] disabled (local dev no-op)");
                return new AgonesLifecycle(null);
            }

            Console.WriteLine("[Agones] connecting to sidecar and sending Ready...");
            var sdk = new AgonesSDK();
            bool ready = false;

            // The Agones sidecar starts a few hundred milliseconds after the game server container.
            // Retry ReadyAsync up to 60 times, 500 ms apart = 30 seconds.
            for (int attempt = 1; attempt <= 60; attempt++)
            {
                try
                {
                    Status status = await sdk.ReadyAsync();
                    if (status.StatusCode == StatusCode.OK)
                    {
                        ready = true;
                        Console.WriteLine("[Agones] Ready");
                        break;
                    }
                }
                catch (Exception ex)
                {
                    if (attempt % 10 == 0 || attempt == 1)
                    {
                        Console.WriteLine($"[Agones] ReadyAsync attempt {attempt}/60: {ex.Message}");
                    }
                }

                await Task.Delay(500);
            }

            if (!ready)
            {
                Console.Error.WriteLine("[Agones] warning: could not become Ready with the Agones sidecar after 30s. Switching to no-op mode.");
                return new AgonesLifecycle(null);
            }

            return new AgonesLifecycle(sdk);
        }

        public void Health()
        {
            if (agones == null || shuttingDown)
            {
                return;
            }

            _ = SendHealthAsync();
        }

        private async Task SendHealthAsync()
        {
            try
            {
                await agones.HealthAsync();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Agones] HealthAsync error: {ex.Message}");
            }
        }

        /// <summary>
        /// The pod got its room from the directory. There are no players yet, so it stays Ready;
        /// it becomes Allocated only when the first player connects.
        /// </summary>
        public Task OnRoomAcquiredAsync(string room)
        {
            Console.WriteLine($"[Agones] holding room {room} (state stays Ready until first player)");
            return Task.CompletedTask;
        }

        public void OnPlayerConnected(ulong peerId)
        {
            bool needAllocate = false;
            lock (stateLock)
            {
                activePlayers.Add(peerId);
                Console.WriteLine($"[Agones] player {peerId} connected (active: {activePlayers.Count})");

                // Someone came back within the grace period: cancel the countdown.
                emptyTimer?.Cancel();
                emptyTimer = null;

                if (agones != null && !allocated && !shuttingDown)
                {
                    allocated = true;
                    needAllocate = true;
                }
            }

            if (needAllocate)
            {
                _ = AllocateAsync();
            }
        }

        private async Task AllocateAsync()
        {
            Console.WriteLine("[Agones] first player joined -> Allocate");
            try
            {
                await agones.AllocateAsync();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Agones] AllocateAsync error: {ex.Message}");
                lock (stateLock)
                {
                    // Allow another try on the next connection.
                    allocated = false;
                }
            }
        }

        public void OnPlayerDisconnected(ulong peerId)
        {
            CancellationTokenSource timer = null;
            lock (stateLock)
            {
                activePlayers.Remove(peerId);
                int remaining = activePlayers.Count;
                Console.WriteLine($"[Agones] player {peerId} disconnected (remaining: {remaining})");

                if (remaining == 0 && allocated && !shuttingDown && agones != null)
                {
                    emptyTimer?.Cancel();
                    timer = emptyTimer = new CancellationTokenSource();
                }
            }

            if (timer != null)
            {
                _ = ShutdownWhenStillEmptyAsync(timer);
            }
        }

        /// <summary>
        /// The room is empty: wait a short while (in case of a brief disconnect),
        /// then Shutdown. The Fleet creates a new Ready GameServer in its place, so a pod is
        /// never Ready while it still holds the room of an earlier session.
        /// </summary>
        private async Task ShutdownWhenStillEmptyAsync(CancellationTokenSource timer)
        {
            Console.WriteLine($"[Agones] room empty, shutting down in {EmptyGrace.TotalSeconds:0}s unless a player returns");
            try
            {
                await Task.Delay(EmptyGrace, timer.Token);
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("[Agones] player returned, shutdown cancelled");
                return;
            }

            lock (stateLock)
            {
                if (timer.IsCancellationRequested || activePlayers.Count > 0)
                {
                    return;
                }
            }

            await OnEmptyTimeout();
        }

        public async Task ShutdownAsync()
        {
            lock (stateLock)
            {
                if (agones == null || shuttingDown)
                {
                    return;
                }

                shuttingDown = true;
                emptyTimer?.Cancel();
            }

            Console.WriteLine("[Agones] Shutting down...");
            try
            {
                await agones.ShutDownAsync();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Agones] ShutDownAsync error: {ex.Message}");
            }
        }

        public void Dispose()
        {
            if (agones != null && !shuttingDown)
            {
                shuttingDown = true;
                try
                {
                    agones.ShutDownAsync().GetAwaiter().GetResult();
                }
                catch
                {
                }
            }
        }
    }
}
