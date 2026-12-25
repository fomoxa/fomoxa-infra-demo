using System;
using System.Collections.Concurrent;
using System.Text;
using Fomoxa.Networking;

namespace MyGame.Server
{
    /// <summary>
    /// Remembers who is who on the pod: the ticket issued by the backend carries the player name (ApplicationData) and reaches
    /// the pod as ConnectionData. The pod accepts every connection that passed the ticket check at once; this class only
    /// links the peer id to the name for the scoreboard reports.
    /// </summary>
    internal sealed class PodAuthenticator : IServerAuthenticator
    {
        private readonly ConcurrentDictionary<ulong, string> players = new ConcurrentDictionary<ulong, string>();

        public void RegisterServer(ServerAuthentication server)
        {
        }

        public void OnServerAuthenticating(ServerAuthenticationContext context)
        {
            string name = context.ConnectionData.IsEmpty ? "" : Encoding.UTF8.GetString(context.ConnectionData.Span);
            players[context.PeerId] = name;
            Console.WriteLine($"[Pod] peer {context.PeerId} is '{(name.Length == 0 ? "(guest)" : name)}'");
            context.Accept();
        }

        public string NameOf(ulong peerId) => players.TryGetValue(peerId, out string name) ? name : "";

        public void Forget(ulong peerId) => players.TryRemove(peerId, out _);
    }
}
