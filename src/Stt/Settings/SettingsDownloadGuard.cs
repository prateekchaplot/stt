namespace Stt.Settings;

/// <summary>
/// Seam for the Models &amp; Diagnostics tab (ticket 06): exposes active download state so the
/// Settings Window can confirm/cancel a download on close.
/// </summary>
public interface ISettingsDownloadGuard
{
    bool IsDownloadActive { get; }

    void CancelDownload();
}
