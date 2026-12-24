// Copied by com.fomoxa.networking from its system models. Edit the package, not this file.
using System.Collections.Generic;
using Fomoxa;

namespace Fomoxa.Networking.Messaging
{
    [Network]
    [Codec("net")]
    [NetworkChannel("net", Channel.ReliableOrdered)]
    public class ObjectIdGrant
    {
        [Network("Array<u32>")]
        [Codec("net")]
        public List<uint> Ids { get; set; } = new List<uint>();
    }
}
