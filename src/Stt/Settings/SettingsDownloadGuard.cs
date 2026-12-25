namespace Stt.Settings;

/// <summary>
/// Seam for the Models &amp; Diagnostics tab (ticket 06): exposes active download state so the
/// Settings Window can confirm/cancel a download on close.
/// </summary>
public interface ISettingsDownloadGuard
{
    bool IsDownloadActive { get; }

    void CancelDownload();

    /// <summary>Cancels any active download and waits for its partial-file cleanup to complete.</summary>
    Task WaitForDownloadToStopAsync();
}
