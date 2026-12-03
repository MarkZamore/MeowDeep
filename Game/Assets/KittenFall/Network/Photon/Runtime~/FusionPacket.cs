using System;
using System.Buffers.Binary;
using System.Text;

namespace MeowDeep.Cloud
{
    internal static class FusionPacket
    {
        const int Header = 13;
        internal const int MaxBinary = 65536;
        const int MaxText = 16 * 1024;
        public const int MaxBytes = Header + MaxText + MaxBinary;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static byte[] Encode(RadioPacket packet)
        {
            int textLength = Utf8.GetByteCount(packet.text ?? "");
            int blobLength = packet.data?.Length ?? 0;
            if (textLength > MaxText || blobLength > MaxBinary)
                throw new ArgumentOutOfRangeException(nameof(packet));
            var bytes = new byte[Header + textLength + blobLength];
            bytes[0] = (byte)packet.op;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1), packet.hostEpoch);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(5), packet.sceneEpoch);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(9), textLength);
            if (textLength > 0) Utf8.GetBytes(packet.text, 0, packet.text.Length, bytes, Header);
            if (blobLength > 0) Buffer.BlockCopy(packet.data, 0, bytes, Header + textLength, blobLength);
            return bytes;
        }

        public static bool TryRead(ReadOnlySpan<byte> bytes, out RadioPacket packet)
        {
            packet = default;
            if (bytes.Length < Header || bytes.Length > MaxBytes) return false;
            int textLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(9));
            if (textLength < 0 || textLength > MaxText || textLength > bytes.Length - Header) return false;
            var blob = bytes.Slice(Header + textLength);
            if (blob.Length > MaxBinary) return false;
            try
            {
                packet = new RadioPacket((RadioOp)bytes[0], textLength == 0 ? null : Utf8.GetString(bytes.Slice(Header, textLength)),
                    blob.IsEmpty ? null : blob.ToArray())
                {
                    hostEpoch = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(1)),
                    sceneEpoch = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(5))
                };
                return true;
            }
            catch (DecoderFallbackException) { return false; }
        }
    }
}
