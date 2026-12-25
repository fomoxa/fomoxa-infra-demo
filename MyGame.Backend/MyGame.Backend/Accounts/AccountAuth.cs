using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Fomoxa.Rpc;
using MyGame.Backend.Models;

namespace MyGame.Backend.Accounts
{
    public sealed class AuthOutcome
    {
        public string Principal { get; init; } = "";

        public string DisplayName { get; init; } = "";

        /// <summary>Set right after a registration or a recovery: the new recovery code (shown exactly once).</summary>
        public string RecoveryCode { get; init; } = "";
    }

    /// <summary>Handles logins with an account: login / register / recover. Shared by the real backend and the mock cluster.</summary>
    public sealed class AccountAuth
    {
        private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

        private readonly AccountService accounts;
        public Metrics? Metrics { get; set; }
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Code, DateTime Expires)> pendingCodes =
            new System.Collections.Concurrent.ConcurrentDictionary<string, (string, DateTime)>();
        private readonly object sweepGate = new object();
        private DateTime nextSweep;

        public AccountAuth(AccountService accounts)
        {
            this.accounts = accounts;
        }

        /// <summary>
        /// Recovery codes that were just issued. The RPC library does not return the login response body to the client, so the code is
        /// kept in memory and the client fetches it with Lobby.TakeRecoveryCode (once, within 10 minutes).
        /// </summary>
        public string TakeRecoveryCode(string principal)
        {
            if (pendingCodes.TryRemove(principal, out var entry) && entry.Expires > DateTime.UtcNow)
            {
                return entry.Code;
            }

            return "";
        }

        public static bool UsesAccounts(PlayerLogin request) =>
            !string.IsNullOrEmpty(request.Mode) || (request.Secret != null && request.Secret.Length > 0);

        public AuthOutcome Authenticate(PlayerLogin request)
        {
            Task<AuthOutcome> work = Task.Run(() => AuthenticateAsync(request));
            if (Task.WaitAny(new Task[] { work }, TimeSpan.FromSeconds(20)) < 0)
            {
                throw new RpcException(new Status(StatusCode.Unavailable, "the account store is not responding"));
            }

            try
            {
                AuthOutcome outcome = work.GetAwaiter().GetResult();
                if (outcome.RecoveryCode.Length > 0)
                {
                    SweepCodes();
                    pendingCodes[outcome.Principal] = (outcome.RecoveryCode, DateTime.UtcNow + CodeLifetime);
                }

                Metrics?.Count("logins_total", $"mode=\"{ModeName(request)}\",result=\"ok\"");
                return outcome;
            }
            catch (AccountException problem)
            {
                Metrics?.Count("logins_total", $"mode=\"{ModeName(request)}\",result=\"fail\"");
                throw LobbyCore.Translate(problem);
            }
            catch (Exception problem) when (problem is HttpRequestException or InvalidOperationException or TaskCanceledException)
            {
                Console.Error.WriteLine($"[Account] store error: {problem.Message}");
                throw new RpcException(new Status(StatusCode.Unavailable, "the account store is not responding"));
            }
        }

        private static string ModeName(PlayerLogin request) => (request.Mode ?? "").ToLowerInvariant() switch
        {
            "register" => "register",
            "recover" => "recover",
            _ => "login",
        };

        private void SweepCodes()
        {
            DateTime now = DateTime.UtcNow;
            lock (sweepGate)
            {
                if (now < nextSweep)
                {
                    return;
                }

                nextSweep = now + TimeSpan.FromMinutes(1);
            }

            foreach (var pair in pendingCodes)
            {
                if (pair.Value.Expires <= now)
                {
                    pendingCodes.TryRemove(pair);
                }
            }
        }

        private async Task<AuthOutcome> AuthenticateAsync(PlayerLogin request)
        {
            string name = (request.Player ?? "").Trim();
            string password = request.Secret == null ? "" : Encoding.UTF8.GetString(request.Secret);
            switch ((request.Mode ?? "").ToLowerInvariant())
            {
                case "register":
                {
                    string recovery = await accounts.RegisterAsync(name, password);
                    return new AuthOutcome { Principal = AccountService.Canonical(name), DisplayName = name, RecoveryCode = recovery };
                }

                case "recover":
                {
                    string code = request.Recovery == null ? "" : Encoding.UTF8.GetString(request.Recovery);
                    string fresh = await accounts.RecoverAsync(name, code, password);
                    string display = (await accounts.GetProfileAsync(name)).Name;
                    return new AuthOutcome { Principal = AccountService.Canonical(name), DisplayName = display, RecoveryCode = fresh };
                }

                default:
                {
                    string display = await accounts.LoginAsync(name, password);
                    return new AuthOutcome { Principal = AccountService.Canonical(name), DisplayName = display };
                }
            }
        }
    }
}
