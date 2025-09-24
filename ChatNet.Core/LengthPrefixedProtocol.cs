using System.Text;
using System.Buffers.Binary;
using System.Threading.Tasks;
using System.Threading;
using System.IO;
using System;

namespace ChatNet.Core
{
    public static class LengthPrefixedProtocol
    {
        public static async Task WriteMessageAsync(Stream stream, string text, CancellationToken ct = default)
        {
            var payload = Encoding.UTF8.GetBytes(text);
            byte[] header = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
            await stream.WriteAsync(header, ct);
            await stream.WriteAsync(payload, ct);
            await stream.FlushAsync(ct);
        }

        public static async Task<string?> ReadMessageAsync(Stream stream, CancellationToken ct = default)
        {
            byte[] header = new byte[4];
            int read = await ReadExactlyAsync(stream, header, 0, 4, ct);
            if (read == 0) return null;
            if (read < 4) throw new IOException("Stream closed during header read.");

            int len = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (len < 0 || len > 8 * 1024 * 1024)
                throw new InvalidDataException($"Invalid length: {len}");

            byte[] payload = new byte[len];
            read = await ReadExactlyAsync(stream, payload, 0, len, ct);
            if (read < len) throw new IOException("Stream cloased during payload read.");

            return Encoding.UTF8.GetString(payload);
        }

        private static async Task<int> ReadExactlyAsync(Stream s, byte[] buf, int offset, int count, CancellationToken ct)
        {
            int total = 0;
            while (total < count)
            {
                int n = await s.ReadAsync(buf.AsMemory(offset + total, count - total), ct);
                if (n == 0) return total;
                total += n;
            }
            return total;
        }
    }
}
