using System;
using Fomoxa.Net.Transports;
using Fomoxa.Networking;
using Fomoxa.Networking.Transports;

namespace MyGame.Server
{
    /// <summary>
    /// The pod's encrypted UDP listener. The ticket key exists only after the pod registered with the directory.
    /// <see cref="EncryptedUdpTransportFactory"/> is immutable, so this factory keeps
    /// the current token and builds the real factory at each <see cref="CreateListener"/>,
    /// the same way <c>EncryptedUdpNetworkTransport</c> does on the Unity side.
    /// </summary>
    internal sealed class PodTransport : ITransportFactory
    {
        private readonly FomoxaRegistry registry;
        private readonly EncryptedUdpTransportFactory client;
        private readonly UdpTransportFactory plainUdp = new UdpTransportFactory();

        private ConnectTokens tokens;
        private string target = "";

        public PodTransport(FomoxaRegistry registry)
        {
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            client = new EncryptedUdpTransportFactory(registry);
        }

        public bool BehindGateway { get; set; } = true;

        public int FrameBudget => client.FrameBudget;

        public void Use(ConnectTokens connectTokens, string name)
        {
            tokens = connectTokens ?? throw new ArgumentNullException(nameof(connectTokens));
            target = name ?? throw new ArgumentNullException(nameof(name));
        }

        public IListenerTransport CreateListener(ushort port, out ushort boundPort)
        {
            if (tokens == null)
            {
                throw new InvalidOperationException("the pod has no ticket key from the directory yet");
            }

            var server = new EncryptedUdpTransportFactory(registry, tokens, target, BehindGateway);
            return server.CreateListener(port, out boundPort);
        }

        public ITransportConnector CreateConnector(string address, ushort port) =>
            plainUdp.CreateConnector(address, port);
    }
}
