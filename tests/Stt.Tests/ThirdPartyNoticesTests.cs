using Stt.Notices;

namespace Stt.Tests;

public sealed class ThirdPartyNoticesTests
{
    [Fact]
    public void Manifest_covers_all_required_components_with_licenses_and_source_links()
    {
        var notices = ThirdPartyNotices.All;
        var ids = notices.Select(n => n.Id).ToArray();

        Assert.Equal(ids.Length, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(9, notices.Count);
        Assert.All(notices, notice =>
        {
            Assert.False(string.IsNullOrWhiteSpace(notice.Id));
            Assert.False(string.IsNullOrWhiteSpace(notice.Component));
            Assert.False(string.IsNullOrWhiteSpace(notice.License));
            AssertHttpsUrl(notice.SourceUrl);
            AssertHttpsUrl(notice.LicenseUrl);
        });

        Assert.Contains(notices, n =>
            n.Id == "openai-whisper-weights" &&
            n.Component.Contains("OpenAI", StringComparison.OrdinalIgnoreCase) &&
            n.Component.Contains("whisper.cpp", StringComparison.OrdinalIgnoreCase) &&
            n.License.Contains("MIT", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("huggingface.co/ggerganov/whisper.cpp", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "silero-vad" &&
            n.Component.Contains("Silero VAD", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("silero-vad", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "whisper-net" &&
            n.Component.Contains("Whisper.net", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("whisper.net", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "whisper-cpp" &&
            n.Component.Contains("whisper.cpp", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("github.com/ggerganov/whisper.cpp", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "naudio" &&
            n.Component.Contains("NAudio", StringComparison.OrdinalIgnoreCase) &&
            n.License.Contains("MIT", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("github.com/naudio/NAudio", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "microsoft-extensions-ai-abstractions" &&
            n.Component.Contains("Microsoft.Extensions.AI.Abstractions", StringComparison.OrdinalIgnoreCase) &&
            n.License.Contains("MIT", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("github.com/dotnet/extensions", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "dotnet-runtime" &&
            n.Component.Contains(".NET", StringComparison.OrdinalIgnoreCase) &&
            n.SourceUrl.Contains("github.com/dotnet/runtime", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "nvidia-cuda-eula" &&
            n.License.Contains("CUDA", StringComparison.OrdinalIgnoreCase) &&
            n.License.Contains("EULA", StringComparison.OrdinalIgnoreCase) &&
            n.LicenseUrl.Contains("docs.nvidia.com/cuda/eula", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(notices, n =>
            n.Id == "nvidia-cudnn-sla" &&
            n.License.Contains("cuDNN", StringComparison.OrdinalIgnoreCase) &&
            n.License.Contains("SLA", StringComparison.OrdinalIgnoreCase) &&
            n.LicenseUrl.Contains("docs.nvidia.com/deeplearning/cudnn", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CUDA_and_cuDNN_notices_explain_redistributed_runtime_and_driver_not_bundled()
    {
        var cuda = ThirdPartyNotices.All.Single(n => n.Id == "nvidia-cuda-eula");
        var cudnn = ThirdPartyNotices.All.Single(n => n.Id == "nvidia-cudnn-sla");

        Assert.Contains("cudart64_12.dll", cuda.Notes);
        Assert.Contains("cublas64_12.dll", cuda.Notes);
        Assert.Contains("cublasLt64_12.dll", cuda.Notes);
        Assert.Contains("nvcuda.dll", cuda.Notes);
        Assert.Contains("driver", cuda.Notes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cudnn", cudnn.Notes, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Render_text_exposes_every_component_license_and_link_for_ui_display()
    {
        var text = ThirdPartyNotices.RenderText();

        Assert.Contains("THIRD-PARTY", text, StringComparison.OrdinalIgnoreCase);
        Assert.All(ThirdPartyNotices.All, notice =>
        {
            Assert.Contains(notice.Component, text);
            Assert.Contains(notice.License, text);
            Assert.Contains(notice.SourceUrl, text);
            Assert.Contains(notice.LicenseUrl, text);
        });
    }

    [Fact]
    public void Manifest_describes_GGML_bin_weights_not_GGUF()
    {
        var weights = ThirdPartyNotices.All.Single(n => n.Id == "openai-whisper-weights");

        Assert.Contains("GGML", weights.Notes, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(".bin", weights.Notes, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GGUF", weights.Notes, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Render_text_inlines_packaged_nvidia_license_texts_when_present_and_falls_back_to_links()
    {
        using var withLicenses = new TempDirectory();
        using var withoutLicenses = new TempDirectory();
        File.WriteAllText(
            Path.Combine(withLicenses.Path, "LICENSE-NVIDIA-CUDA-EULA.txt"),
            "CUDA TEXT SENTINEL");
        File.WriteAllText(
            Path.Combine(withLicenses.Path, "LICENSE-NVIDIA-CUDNN-SLA.txt"),
            "CUDNN TEXT SENTINEL");

        var inline = ThirdPartyNotices.RenderText(withLicenses.Path);
        var fallback = ThirdPartyNotices.RenderText(withoutLicenses.Path);

        Assert.Contains("CUDA TEXT SENTINEL", inline);
        Assert.Contains("CUDNN TEXT SENTINEL", inline);
        Assert.Contains("LICENSE-NVIDIA-CUDA-EULA.txt", inline);
        Assert.DoesNotContain("CUDA TEXT SENTINEL", fallback);
        Assert.Contains("https://docs.nvidia.com/cuda/eula/index.html", fallback);
        Assert.Contains("https://docs.nvidia.com/deeplearning/cudnn/latest/reference/eula.html", fallback);
    }

    private static void AssertHttpsUrl(string value)
    {
        Assert.True(Uri.TryCreate(value, UriKind.Absolute, out var uri), $"'{value}' must be an absolute URL.");
        Assert.Equal(Uri.UriSchemeHttps, uri!.Scheme);
    }
}
