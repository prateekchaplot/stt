using System.Globalization;
using Stt.Hardware;

namespace Stt.Models;

public enum ModelAvailability
{
    Available,
    UnsupportedHardware,
    InsufficientVram,
    InsufficientDisk,
    InsufficientVramAndDisk,
}

public sealed record ModelFit(
    TranscriptionModelEntry Model,
    ModelAvailability Availability,
    bool IsEnabled,
    bool IsRecommended,
    string? DisabledReason);

public sealed record ModelRecommendation(
    HardwareReport Hardware,
    IReadOnlyList<ModelFit> Models,
    TranscriptionModelEntry? Recommended,
    string? Guidance)
{
    public ModelFit? RecommendedFit =>
        Recommended is null
            ? null
            : Models.FirstOrDefault(fit => ReferenceEquals(fit.Model, Recommended));
}

/// <summary>
/// Ranks the pinned catalog against detected hardware: disables non-fitting models and
/// recommends the highest-measured-accuracy fitting model (default/fp16 when it fits, else q8_0).
/// </summary>
public static class ModelCatalogRanker
{
    public const string UnsupportedHardwareReason = "Unsupported hardware";
    public const string NoFittingModelGuidance =
        "No catalog Transcription Model fits the available VRAM and disk space. " +
        "Free disk space or use a machine with more VRAM.";

    public static ModelRecommendation Rank(ModelCatalog catalog, HardwareReport hardware)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(hardware);

        if (!hardware.IsSupported)
        {
            var unsupportedModels = catalog.Entries
                .Select(entry => new ModelFit(
                    entry,
                    ModelAvailability.UnsupportedHardware,
                    IsEnabled: false,
                    IsRecommended: false,
                    DisabledReason: UnsupportedHardwareReason))
                .ToArray();
            return new ModelRecommendation(
                hardware,
                Array.AsReadOnly(unsupportedModels),
                Recommended: null,
                Guidance: hardware.Guidance);
        }

        var totalVramMb = Math.Max(0, hardware.TotalVramMb ?? 0);
        var freeDiskBytes = Math.Max(0, hardware.FreeDiskBytes);
        var fits = new List<(TranscriptionModelEntry Entry, ModelAvailability Availability, bool Enabled, string? Reason)>();

        foreach (var entry in catalog.Entries)
        {
            var fitsVram = totalVramMb >= entry.PeakVramMb;
            var fitsDisk = freeDiskBytes >= entry.ExactBytes;
            var availability = (fitsVram, fitsDisk) switch
            {
                (true, true) => ModelAvailability.Available,
                (false, true) => ModelAvailability.InsufficientVram,
                (true, false) => ModelAvailability.InsufficientDisk,
                (false, false) => ModelAvailability.InsufficientVramAndDisk,
            };
            var reason = availability switch
            {
                ModelAvailability.Available => null,
                ModelAvailability.InsufficientVram =>
                    $"Needs {entry.PeakVramMb.ToString("N0", CultureInfo.InvariantCulture)} MB VRAM; " +
                    $"{totalVramMb.ToString("N0", CultureInfo.InvariantCulture)} MB detected.",
                ModelAvailability.InsufficientDisk =>
                    $"Needs {FormatBytes(entry.ExactBytes)} free disk; {FormatBytes(freeDiskBytes)} available.",
                ModelAvailability.InsufficientVramAndDisk =>
                    $"Needs {entry.PeakVramMb.ToString("N0", CultureInfo.InvariantCulture)} MB VRAM and " +
                    $"{FormatBytes(entry.ExactBytes)} free disk; {totalVramMb.ToString("N0", CultureInfo.InvariantCulture)} MB VRAM and " +
                    $"{FormatBytes(freeDiskBytes)} free.",
                _ => null,
            };
            fits.Add((entry, availability, availability == ModelAvailability.Available, reason));
        }

        var bestIndex = -1;
        for (var i = 0; i < fits.Count; i++)
        {
            if (!fits[i].Enabled)
                continue;
            if (bestIndex < 0 || Prefer(fits[i].Entry, fits[bestIndex].Entry, ModelCatalog.DefaultId))
                bestIndex = i;
        }

        var models = new ModelFit[fits.Count];
        for (var i = 0; i < fits.Count; i++)
        {
            var item = fits[i];
            models[i] = new ModelFit(
                item.Entry,
                item.Availability,
                item.Enabled,
                IsRecommended: i == bestIndex,
                item.Reason);
        }

        var recommended = bestIndex < 0 ? null : fits[bestIndex].Entry;
        return new ModelRecommendation(
            hardware,
            Array.AsReadOnly(models),
            recommended,
            Guidance: recommended is null ? NoFittingModelGuidance : null);
    }

    private static bool Prefer(TranscriptionModelEntry candidate, TranscriptionModelEntry current, string defaultId)
    {
        var candidateWer = candidate.Accuracy.ContentWer;
        var currentWer = current.Accuracy.ContentWer;

        if (candidateWer is not null && currentWer is not null)
            return candidateWer < currentWer;
        if (candidateWer is not null)
            return true;
        if (currentWer is not null)
            return false;

        var candidateIsDefault = string.Equals(candidate.Id, defaultId, StringComparison.Ordinal);
        var currentIsDefault = string.Equals(current.Id, defaultId, StringComparison.Ordinal);
        return candidateIsDefault && !currentIsDefault;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1_000_000_000L)
            return (bytes / 1_000_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        if (bytes >= 1_000_000L)
            return (bytes / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
        if (bytes >= 1_000L)
            return (bytes / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        return bytes.ToString(CultureInfo.InvariantCulture) + " bytes";
    }
}
