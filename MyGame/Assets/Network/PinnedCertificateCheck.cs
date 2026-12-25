using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Fomoxa.Networking.Transports;

namespace MyGame.Network
{
    /// <summary>
    /// Checks the backend's TLS certificate by the SHA-256 fingerprint of the leaf certificate (certificate pinning).
    /// For self-signed certificates in development or on an internal network; a certificate from a public CA needs no pin
    /// (leave the pin empty and RoomJoiner uses the Mozilla root set that ships with the library).
    /// </summary>
    public sealed class PinnedCertificateCheck : ITlsCertificateCheck
    {
        private readonly byte[] pin;

        public PinnedCertificateCheck(string sha256Hex)
        {
            pin = Parse(sha256Hex);
        }

        public static bool IsValidPin(string value)
        {
            try
            {
                return Parse(value).Length == 32;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public bool Accepts(string host, IReadOnlyList<byte[]> chain, out string rejection)
        {
            if (chain == null || chain.Count == 0)
            {
                rejection = "the server sent no certificate";
                return false;
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] actual = sha.ComputeHash(chain[0]);
                if (CryptographicOperations.FixedTimeEquals(actual, pin))
                {
                    rejection = null;
                    return true;
                }
            }

            rejection = "the server certificate fingerprint does not match the configured pin";
            return false;
        }

        private static byte[] Parse(string hex)
        {
            string clean = (hex ?? "").Replace(":", "").Replace(" ", "").Trim();
            if (clean.Length % 2 != 0)
            {
                throw new FormatException("the pin must be a hex string");
            }

            var bytes = new byte[clean.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(clean.Substring(i * 2, 2), 16);
            }

            return bytes;
        }
    }
}
