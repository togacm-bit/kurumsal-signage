using KurumsalSignage.Infrastructure.Storage;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class LocalContentFileStorageTests
{
    [Fact]
    public async Task SaveAsync_WhenCopyFailsWithIoError_RemovesPartialFileAndRethrows()
    {
        await AssertLeavesNoPartialFileAsync(new IOException("disk full"));
    }

    [Fact]
    public async Task SaveAsync_WhenCopyIsCancelled_RemovesPartialFileAndRethrows()
    {
        await AssertLeavesNoPartialFileAsync(new OperationCanceledException());
    }

    private static async Task AssertLeavesNoPartialFileAsync(Exception failure)
    {
        var root = Path.Combine(Path.GetTempPath(), "ks-storage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new LocalContentFileStorage(new ContentStorageOptions(root));
            var source = new FailingStream([1, 2, 3], failure);

            var act = () => storage.SaveAsync(source, ".bin", CancellationToken.None);

            var thrown = await Assert.ThrowsAnyAsync<Exception>(act);
            Assert.Same(failure, thrown);
            Assert.True(Directory.Exists(root));
            Assert.Empty(Directory.GetFiles(root));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private sealed class FailingStream(byte[] firstChunk, Exception failure) : Stream
    {
        private bool _delivered;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_delivered)
            {
                _delivered = true;
                firstChunk.CopyTo(buffer.Span);
                return ValueTask.FromResult(firstChunk.Length);
            }

            return ValueTask.FromException<int>(failure);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
