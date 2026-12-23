using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Stt.Audio;

/// <summary>
/// NAudio WASAPI shared-mode, event-driven capture from the Windows default recording device
/// at the device mix format. Missing/disabled device fails immediately with a typed exception.
/// </summary>
public sealed class DefaultAudioCaptureFactory : IAudioCaptureFactory
{
    public IAudioCapture CreateDefault()
    {
        MMDeviceEnumerator? enumerator = null;
        MMDevice? device = null;
        try
        {
            enumerator = new MMDeviceEnumerator();
            if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia))
                throw new AudioCaptureUnavailableException("no default recording device");

            device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            if (device.State != DeviceState.Active)
                throw new AudioCaptureUnavailableException($"default recording device is not active: {device.State}");

            var capture = new WasapiCapture(device, useEventSync: true)
            {
                ShareMode = AudioClientShareMode.Shared,
            };
            return new WasapiAudioCapture(capture);
        }
        catch (AudioCaptureUnavailableException)
        {
            device?.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            device?.Dispose();
            throw new AudioCaptureUnavailableException("default recording device unavailable", ex);
        }
        finally
        {
            enumerator?.Dispose();
        }
    }
}

public sealed class WasapiAudioCapture : IAudioCapture
{
    private readonly WasapiCapture _capture;
    private readonly PcmFormat _format;
    private bool _acceptData;
    private bool _stopRequested;
    private bool _disposed;

    public WasapiAudioCapture(WasapiCapture capture)
    {
        _capture = capture ?? throw new ArgumentNullException(nameof(capture));
        _format = PcmFormat.FromWaveFormat(capture.WaveFormat);
        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
    }

    public PcmFormat Format => _format;

    public event Action<ReadOnlyMemory<byte>>? DataAvailable;

    public event Action<Exception>? CaptureFailed;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            _stopRequested = false;
            _acceptData = true;
            _capture.StartRecording();
        }
        catch (Exception ex)
        {
            _acceptData = false;
            throw new AudioCaptureUnavailableException("failed to start default recording device", ex);
        }
    }

    public void Stop()
    {
        if (_disposed || _stopRequested)
            return;
        _stopRequested = true;
        try
        {
            _capture.StopRecording();
        }
        finally
        {
            _acceptData = false;
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (_disposed || !_acceptData || e.BytesRecorded <= 0)
            return;
        DataAvailable?.Invoke(new ReadOnlyMemory<byte>(e.Buffer, 0, e.BytesRecorded));
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed || _stopRequested)
            return;
        if (e.Exception is not null)
            CaptureFailed?.Invoke(e.Exception);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _acceptData = false;
        _capture.DataAvailable -= OnDataAvailable;
        _capture.RecordingStopped -= OnRecordingStopped;
        try
        {
            _capture.Dispose();
        }
        catch
        {
        }
    }
}
