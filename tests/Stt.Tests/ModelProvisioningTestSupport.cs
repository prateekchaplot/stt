using System.Security.Cryptography;
using System.Text;
using Stt.Backend;
using Stt.Models;

namespace Stt.Tests;

internal static class ModelTestData
{
    public static string Sha256Hex(string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    public static TranscriptionModelEntry Entry(string id, string fileName, string content, string url) =>
        ModelCatalog.Fp16Entry with
        {
            Id = id,
            DisplayName = id,
            FileName = fileName,
            DownloadUrl = new Uri(url),
            ExactBytes = Encoding.UTF8.GetByteCount(content),
            Sha256 = Sha256Hex(content),
        };

    public static ModelArtifact VadArtifact(string content = "vad!") => new(
        Id: "silero-vad-test",
        DisplayName: "Silero VAD test",
        FileName: VadModelLocator.FileName,
        DownloadUrl: new Uri("https://example.test/ggml-silero-v6.2.0.bin"),
        ExactBytes: Encoding.UTF8.GetByteCount(content),
        Sha256: Sha256Hex(content));
}

internal sealed class FakeDownloadSource : IModelDownloadSource
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Func<CancellationToken, Task<Stream>>> _handlers = new(StringComparer.Ordinal);
    private readonly List<Uri> _requestedUrls = new();

    public IReadOnlyList<Uri> RequestedUrls
    {
        get
        {
            lock (_gate) return _requestedUrls.ToArray();
        }
    }

    public int OpenCalls
    {
        get
        {
            lock (_gate) return _requestedUrls.Count;
        }
    }

    public void ServeText(Uri url, string content) =>
        Serve(url, Encoding.UTF8.GetBytes(content));

    public void Serve(Uri url, byte[] content) =>
        Serve(url, _ => Task.FromResult<Stream>(new MemoryStream(content, writable: false)));

    public void Serve(Uri url, Func<CancellationToken, Task<Stream>> factory)
    {
        lock (_gate) _handlers[url.AbsoluteUri] = factory;
    }

    public Task<Stream> OpenReadAsync(Uri url, CancellationToken cancellationToken)
    {
        Func<CancellationToken, Task<Stream>>? factory;
        lock (_gate)
        {
            _requestedUrls.Add(url);
            _handlers.TryGetValue(url.AbsoluteUri, out factory);
        }

        if (factory is null)
            throw new HttpRequestException("No test response registered for " + url);
        return factory(cancellationToken);
    }
}

internal sealed class FakeDiskSpaceProbe : IModelDiskSpaceProbe
{
    private readonly object _gate = new();
    private readonly List<string> _queriedDirectories = new();

    public long FreeBytes { get; set; } = long.MaxValue / 4;

    public IReadOnlyList<string> QueriedDirectories
    {
        get
        {
            lock (_gate) return _queriedDirectories.ToArray();
        }
    }

    public long GetFreeBytes(string directory)
    {
        lock (_gate) _queriedDirectories.Add(directory);
        return FreeBytes;
    }
}

internal sealed class RecordingProgress : IProgress<ModelDownloadProgress>
{
    private readonly object _gate = new();
    private readonly List<ModelDownloadProgress> _items = new();

    public Action<ModelDownloadProgress>? OnReport { get; set; }

    public IReadOnlyList<ModelDownloadProgress> Items
    {
        get
        {
            lock (_gate) return _items.ToArray();
        }
    }

    public void Report(ModelDownloadProgress value)
    {
        lock (_gate) _items.Add(value);
        OnReport?.Invoke(value);
    }
}

/// <summary>Emits a fixed prefix, then blocks until cancellation is requested.</summary>
internal sealed class BlockingDownloadStream : Stream
{
    private readonly byte[] _prefix;
    private int _offset;
    private int _disposed;

    public BlockingDownloadStream(string prefix)
    {
        _prefix = Encoding.UTF8.GetBytes(prefix);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_offset < _prefix.Length)
        {
            var count = Math.Min(buffer.Length, _prefix.Length - _offset);
            _prefix.AsSpan(_offset, count).CopyTo(buffer.Span);
            _offset += count;
            return count;
        }

        await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        Interlocked.Exchange(ref _disposed, 1);
        base.Dispose(disposing);
    }
}
