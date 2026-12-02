using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace TermDeck.Core.Keys;

/// <summary>Helpers for the SSH wire format (RFC 4251) and OpenSSH public key lines.</summary>
public static class SshKeyFormat
{
    public sealed class Writer
    {
        private readonly MemoryStream _ms = new();

        public Writer UInt32(uint value)
        {
            Span<byte> b = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(b, value);
            _ms.Write(b);
            return this;
        }

        public Writer String(ReadOnlySpan<byte> value)
        {
            UInt32((uint)value.Length);
            _ms.Write(value);
            return this;
        }

        public Writer String(string value) => String(Encoding.UTF8.GetBytes(value));

        /// <summary>Unsigned big-endian integer as an SSH mpint (leading zero if the high bit is set).</summary>
        public Writer MPInt(ReadOnlySpan<byte> unsignedBigEndian)
        {
            var i = 0;
            while (i < unsignedBigEndian.Length - 1 && unsignedBigEndian[i] == 0) i++;
            var trimmed = unsignedBigEndian[i..];
            if (trimmed.Length > 0 && (trimmed[0] & 0x80) != 0)
            {
                var padded = new byte[trimmed.Length + 1];
                trimmed.CopyTo(padded.AsSpan(1));
                return String(padded);
            }
            return String(trimmed);
        }

        public Writer Raw(ReadOnlySpan<byte> bytes)
        {
            _ms.Write(bytes);
            return this;
        }

        public int Length => (int)_ms.Length;

        public byte[] ToArray() => _ms.ToArray();
    }

    /// <summary>Reads the first string (the key type) of a public key blob.</summary>
    public static string ReadKeyType(ReadOnlySpan<byte> blob)
    {
        var len = (int)BinaryPrimitives.ReadUInt32BigEndian(blob);
        return Encoding.ASCII.GetString(blob.Slice(4, len));
    }

    public static string Fingerprint(ReadOnlySpan<byte> publicBlob) =>
        Convert.ToBase64String(SHA256.HashData(publicBlob)).TrimEnd('=');

    public static string PublicKeyLine(ReadOnlySpan<byte> publicBlob, string comment)
    {
        var line = ReadKeyType(publicBlob) + " " + Convert.ToBase64String(publicBlob);
        return string.IsNullOrWhiteSpace(comment) ? line : line + " " + comment.Trim();
    }

    public static byte[] ToUnsignedBigEndian(BigInteger value) => value.ToByteArray(isUnsigned: true, isBigEndian: true);
}
