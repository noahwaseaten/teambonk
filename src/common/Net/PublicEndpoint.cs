using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using LiteNetLib.Layers;

namespace TeamBonk.Common.Net
{
    /// <summary>
    /// A public address as a short code. The host's invite ("TB-") goes to a friend; the friend's reply ("RE-") goes back, so
    /// that both routers are opened from the inside and the two computers reach each other without any server in between.
    /// </summary>
    public static class InviteCode
    {
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // no I, L, O, U

        /// <summary>Letters of an invite that are new for every lobby, or whoever once had a code could come back for good.</summary>
        public const int KeyLength = 4;

        /// <summary>An account is public, unlike an address, so there the key alone has to keep strangers out.</summary>
        public const int AccountKeyLength = 8;

        /// <summary>What every Steam account number of a person starts with; the code has only the rest.</summary>
        private const ulong AccountBase = 76561197960265728;

        /// <summary>The code in a copied message, or the text as it is.</summary>
        public static string FindIn(string text)
        {
            var code = System.Text.RegularExpressions.Regex.Match(text, @"\b(?:T[BS]-\w{4}(?:-\w{4}){3}|RE-\w{4}(?:-\w{4}){2})\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return code.Success ? code.Value : text;
        }

        /// <summary>An invite that names the host's Steam account and contains no address.</summary>
        public static string EncodeAccount(ulong account, string key)
        {
            var number = (uint)(account - AccountBase);
            var value = (ulong)number << 8 | AccountChecksum(number, key);
            var letters = new string(Enumerable.Range(0, 8).Select(i => Alphabet[(int)(value >> (35 - (5 * i)) & 31)]).ToArray()) + key;
            return "TS-" + string.Join('-', letters.Chunk(4).Select(part => new string(part)));
        }

        public static bool TryDecodeAccount(string? text, out ulong account, out string key)
        {
            (account, key) = (0, "");
            var code = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            if (code.Length != 10 + AccountKeyLength || !code.StartsWith("TS", StringComparison.Ordinal))
            {
                return false;
            }

            code = code[2..].Replace('O', '0').Replace('I', '1').Replace('L', '1');
            if (code.Any(letter => !Alphabet.Contains(letter)))
            {
                return false;
            }

            var value = code[..8].Aggregate(0UL, (sum, letter) => sum << 5 | (uint)Alphabet.IndexOf(letter));
            key = code[8..];
            account = AccountBase + (value >> 8);
            return (value & 0xFF) == AccountChecksum((uint)(value >> 8), key);
        }

        private static uint AccountChecksum(uint number, string key) =>
            BitConverter.GetBytes(number).Concat(key.Select(letter => (byte)letter)).Aggregate(5u, (sum, b) => (sum * 31 + b) % 251);

        public static string NewKey(int length = KeyLength) => new(Enumerable.Range(0, length).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(32)]).ToArray());

        /// <summary>An invite carries the lobby's key, a reply has none.</summary>
        public static string Encode(IPEndPoint address, bool reply, string key = "")
        {
            var bytes = new byte[8];
            address.Address.GetAddressBytes().CopyTo(bytes, 2);
            bytes[6] = (byte)(address.Port >> 8);
            bytes[7] = (byte)address.Port;
            var value = (ulong)IPAddress.NetworkToHostOrder(BitConverter.ToInt64(bytes)) << 12 | Checksum(bytes, reply, key);
            var code = "";
            for (var i = 0; i < 12; i++, value >>= 5)
            {
                code = Alphabet[(int)(value & 31)] + (i is 4 or 8 ? "-" : "") + code;
            }

            return (reply ? "RE-" : "TB-") + code + (key.Length > 0 ? "-" + key : "");
        }

        public static bool TryDecode(string? text, out IPEndPoint address, out bool reply, out string key)
        {
            address = new IPEndPoint(IPAddress.None, 0);
            var code = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            reply = code.StartsWith("RE", StringComparison.Ordinal);
            key = "";
            if (code.Length != (reply ? 14 : 14 + KeyLength) || (!reply && !code.StartsWith("TB", StringComparison.Ordinal)))
            {
                return false;
            }

            ulong value = 0;
            code = code[2..].Replace('O', '0').Replace('I', '1').Replace('L', '1');
            key = code[12..];
            foreach (var letter in code[..12])
            {
                var digit = Alphabet.IndexOf(letter);
                if (digit < 0)
                {
                    return false;
                }

                value = value << 5 | (uint)digit;
            }

            var bytes = BitConverter.GetBytes(IPAddress.HostToNetworkOrder((long)(value >> 12)));
            address = new IPEndPoint(new IPAddress(bytes[2..6]), bytes[6] << 8 | bytes[7]);
            return address.Port != 0 && (value & 0xFFF) == Checksum(bytes, reply, key);
        }

        /// <summary>12 bits: a mistyped code is noticed at once instead of after minutes of waiting.</summary>
        private static uint Checksum(byte[] bytes, bool reply, string key) =>
            bytes.Concat(key.Select(letter => (byte)letter)).Aggregate(reply ? 7u : 3u, (sum, b) => (sum * 31 + b) % 4093);
    }

    /// <summary>
    /// Asks public STUN servers (RFC 5389) how this computer's address looks from outside. It has to go through the session's
    /// own socket, because a router gives every socket another port, so it sits underneath LiteNetLib.
    /// </summary>
    internal sealed class StunLayer : PacketLayerBase
    {
        private const int HeaderLength = 20;
        private static readonly byte[] Cookie = { 0x21, 0x12, 0xA4, 0x42 };

        private readonly byte[] transaction = RandomNumberGenerator.GetBytes(12);
        private readonly ConcurrentDictionary<IPEndPoint, IPEndPoint> answers = new();

        /// <summary>Tests: a router. Address, whether the packet comes in; false drops it.</summary>
        public Func<IPEndPoint, bool, bool>? Router;

        public StunLayer() : base(0)
        {
        }

        public IPEndPoint? Address => answers.Values.FirstOrDefault();

        /// <summary>The router shows every contact another port, so a friend cannot be told the right one.</summary>
        public bool Varies => answers.Values.Distinct().Count() > 1;

        public byte[] Question()
        {
            var packet = new byte[HeaderLength];
            packet[1] = 1; // binding request
            Cookie.CopyTo(packet, 4);
            transaction.CopyTo(packet, 8);
            return packet;
        }

        public override void ProcessOutBoundPacket(ref IPEndPoint endPoint, ref byte[] data, ref int offset, ref int length)
        {
            Router?.Invoke(endPoint, false);

            // LiteNetLib puts one byte of its own in front, which a STUN server would not understand.
            if (length == HeaderLength + 1 && data.AsSpan(offset + 5, 4).SequenceEqual(Cookie) && data.AsSpan(offset + 9, 12).SequenceEqual(transaction))
            {
                offset++;
                length--;
            }
        }

        public override void ProcessInboundPacket(ref IPEndPoint endPoint, ref byte[] data, ref int length)
        {
            if (Router?.Invoke(endPoint, true) == false)
            {
                length = 0;
            }

            if (length < HeaderLength || !data.AsSpan(4, 4).SequenceEqual(Cookie) || !data.AsSpan(8, 12).SequenceEqual(transaction))
            {
                return;
            }

            for (var at = HeaderLength; at + 12 <= length;)
            {
                var type = data[at] << 8 | data[at + 1];
                var size = data[at + 2] << 8 | data[at + 3];
                if (type == 0x0020 && size == 8 && data[at + 5] == 1) // XOR-MAPPED-ADDRESS, IPv4
                {
                    var ip = new byte[4];
                    for (var i = 0; i < 4; i++)
                    {
                        ip[i] = (byte)(data[at + 8 + i] ^ Cookie[i]);
                    }

                    var port = (data[at + 6] ^ Cookie[0]) << 8 | (data[at + 7] ^ Cookie[1]);
                    answers[new IPEndPoint(endPoint.Address, endPoint.Port)] = new IPEndPoint(new IPAddress(ip), port);
                    break;
                }

                at += 4 + (size + 3) / 4 * 4;
            }

            length = 0; // not for LiteNetLib
        }
    }
}
