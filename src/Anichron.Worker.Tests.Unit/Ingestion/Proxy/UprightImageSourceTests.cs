using Anichron.Core.Domain;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class UprightImageSourceTests
{
    private static readonly byte[] PhotoBytes = [0x01, 0x02, 0x03];

    private static ProxyBound[] Bounds() => [new(ProxyEdge.ShortEdge, 300), new(ProxyEdge.LongEdge, 1920)];

    private readonly IUprightImageDecoder decoder = Substitute.For<IUprightImageDecoder>();
    private readonly IVideoFrameExtractor frameExtractor = Substitute.For<IVideoFrameExtractor>();
    private readonly MockFileSystem fileSystem = new(new Dictionary<string, MockFileData>
    {
        ["/data/originals/mira/photo.jpg"] = new MockFileData(PhotoBytes),
        ["/data/originals/mira/live.heic"] = new MockFileData(PhotoBytes),
        ["/data/originals/mira/clip.mov"] = new MockFileData([0x09]),
    });

    private UprightImageSource Source() => new(decoder, frameExtractor);

    [Fact]
    public async Task LoadAsync_Photo_DecodesItsBytesWithTheBoundsAsync()
    {
        using var decoded = TestImages.Blank(3, 2);
        decoder.DecodeAsync(
                Arg.Is<byte[]>(b => b.SequenceEqual(PhotoBytes)),
                Arg.Is<IReadOnlyCollection<ProxyBound>>(b => b.SequenceEqual(Bounds())),
                Arg.Any<CancellationToken>())
            .Returns(decoded);

        var image = await Source().LoadAsync(
            new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image),
            FakeOriginalFiles.Held(fileSystem, "/data/originals/mira/photo.jpg"),
            Bounds(),
            TestContext.Current.CancellationToken);

        image.Should().BeSameAs(decoded);
        await frameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadAsync_LivePhoto_DecodesThePhotoWithTheBoundsAsync()
    {
        using var decoded = TestImages.Blank(3, 2);
        decoder.DecodeAsync(
                Arg.Is<byte[]>(b => b.SequenceEqual(PhotoBytes)),
                Arg.Is<IReadOnlyCollection<ProxyBound>>(b => b.SequenceEqual(Bounds())),
                Arg.Any<CancellationToken>())
            .Returns(decoded);

        var image = await Source().LoadAsync(
            new LivePhotoPairItem("/data/originals/mira/live.heic", "live.heic", "/data/originals/mira/live.mov", "live.mov"),
            FakeOriginalFiles.Held(fileSystem, "/data/originals/mira/live.heic"),
            Bounds(),
            TestContext.Current.CancellationToken);

        image.Should().BeSameAs(decoded);
        await frameExtractor.DidNotReceiveWithAnyArgs().ExtractAsync(default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadAsync_Video_ExtractsItsFrameWithoutReadingTheFileAsync()
    {
        using var frame = TestImages.Blank(3, 2);
        frameExtractor.ExtractAsync(new VideoInput("/proc/held/data/originals/mira/clip.mov", "mov"), Arg.Any<CancellationToken>())
            .Returns(frame);

        var image = await Source().LoadAsync(
            new SingleFileItem("/data/originals/mira/clip.mov", "clip.mov", MediaType.Video),
            FakeOriginalFiles.Held(fileSystem, "/data/originals/mira/clip.mov"),
            Bounds(),
            TestContext.Current.CancellationToken);

        image.Should().BeSameAs(frame);
        await decoder.DidNotReceiveWithAnyArgs().DecodeAsync(default!, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task LoadAsync_Photo_HoldsTheOriginalInMemoryOnceAsync()
    {
        const int length = 16 * 1024 * 1024;
        var recording = new RecordingDecoder();
        using var original = new ZeroedOriginal(length);
        var before = GC.GetAllocatedBytesForCurrentThread();

        using var image = await new UprightImageSource(recording, frameExtractor).LoadAsync(
            new SingleFileItem("/data/originals/mira/photo.jpg", "photo.jpg", MediaType.Image),
            original,
            Bounds(),
            TestContext.Current.CancellationToken);

        recording.Length.Should().Be(length);
        (recording.AllocatedAtDecode - before).Should().BeLessThan(length + (length / 2));
    }

    private sealed class RecordingDecoder : IUprightImageDecoder
    {
        public int Length { get; private set; }

        public long AllocatedAtDecode { get; private set; }

        public Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
        {
            AllocatedAtDecode = GC.GetAllocatedBytesForCurrentThread();
            Length = original.Length;
            return Task.FromResult(TestImages.Blank(3, 2));
        }
    }

    private sealed class ZeroedOriginal(int length) : OriginalFile
    {
        public override long Length => length;

        public override DateTime LastWriteTimeUtc => DateTime.UnixEpoch;

        public override string ProcessPath => "/proc/held/zeroed";

        public override Stream OpenRead() => new ZeroStream(length);

        protected override void Dispose(bool disposing)
        {
        }
    }

    private sealed class ZeroStream(long length) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = (int)Math.Min(count, length - Position);
            Position += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = (int)Math.Min(buffer.Length, length - Position);
            Position += read;
            return ValueTask.FromResult(read);
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
