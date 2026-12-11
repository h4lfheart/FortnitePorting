using System.Buffers;

namespace FortnitePorting.Shared.Extensions;

public static class StreamExtensions
{
    extension(Stream stream)
    {
        public byte[] ReadToEnd()
        {
            if (stream.CanSeek)
                stream.Position = 0;
            var bytes = new BinaryReader(stream).ReadBytes((int) stream.Length);
            return bytes;
        }

        public async Task CopyToAsync(Stream destination, Action<long>? progress, CancellationToken cancellationToken = default)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(81920);
            try
            {
                long totalBytesRead = 0;
                int bytesRead;
                while ((bytesRead = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    totalBytesRead += bytesRead;
                    progress?.Invoke(totalBytesRead);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}
