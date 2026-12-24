using System.Buffers.Binary;

namespace Stt.Audio;

/// <summary>
/// Splits arbitrary capture chunks into complete PCM frames, carrying a partial frame
/// across chunk boundaries. Shared by the capture buffer and the live Silence Rule.
/// </summary>
internal sealed class PcmFrameSplitter
{
    private readonly int _frameSize;
    private readonly byte[] _pendingFrame;
    private int _pendingCount;

    public PcmFrameSplitter(PcmFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        _frameSize = format.FrameSize;
        _pendingFrame = new byte[_frameSize];
    }

    public void Process(ReadOnlySpan<byte> bytes, PcmFrameHandler onFrame)
    {
        ArgumentNullException.ThrowIfNull(onFrame);
        if (bytes.IsEmpty)
            return;

        if (_pendingCount > 0)
        {
            var needed = _frameSize - _pendingCount;
            var take = Math.Min(needed, bytes.Length);
            bytes[..take].CopyTo(_pendingFrame.AsSpan(_pendingCount));
            _pendingCount += take;
            bytes = bytes[take..];
            if (_pendingCount == _frameSize)
            {
                onFrame(_pendingFrame);
                _pendingCount = 0;
            }
        }

        while (bytes.Length >= _frameSize)
        {
            onFrame(bytes[.._frameSize]);
            bytes = bytes[_frameSize..];
        }

        if (bytes.Length > 0)
        {
            bytes.CopyTo(_pendingFrame);
            _pendingCount = bytes.Length;
        }
    }

    public void Reset()
    {
        _pendingCount = 0;
        if (_pendingFrame.Length > 0)
            _pendingFrame.AsSpan().Clear();
    }
}

internal delegate void PcmFrameHandler(ReadOnlySpan<byte> frame);
