using System.Text;

namespace Stt.Notices;

public sealed record ThirdPartyNotice(
    string Id,
    string Component,
    string License,
    string SourceUrl,
    string LicenseUrl,
    string Notes);

/// <summary>
/// Third-party notices manifest for the distributed package and the Diagnostics tab license
/// viewer. Source links point at upstream projects and NVIDIA license texts.
/// </summary>
public static class ThirdPartyNotices
{
    public static IReadOnlyList<string> PackagedNvidiaLicenseFiles { get; } = Array.AsReadOnly(new[]
    {
        "LICENSE-NVIDIA-CUDA-EULA.txt",
        "LICENSE-NVIDIA-CUDNN-SLA.txt",
    });

    public static IReadOnlyList<ThirdPartyNotice> All { get; } = Array.AsReadOnly(new[]
    {
        new ThirdPartyNotice(
            Id: "openai-whisper-weights",
            Component: "OpenAI Whisper / whisper.cpp Transcription Model weights",
            License: "MIT (OpenAI Whisper and whisper.cpp)",
            SourceUrl: "https://huggingface.co/ggerganov/whisper.cpp",
            LicenseUrl: "https://github.com/openai/whisper/blob/main/LICENSE",
            Notes:
                "large-v3-turbo GGML Transcription Model weights (.bin, fp16 and q8_0) are downloaded from " +
                "ggerganov/whisper.cpp on Hugging Face and converted from OpenAI Whisper weights."),
        new ThirdPartyNotice(
            Id: "silero-vad",
            Component: "Silero VAD",
            License: "MIT",
            SourceUrl: "https://github.com/snakers4/silero-vad",
            LicenseUrl: "https://github.com/snakers4/silero-vad/blob/master/LICENSE",
            Notes:
                "Silero VAD weights ggml-silero-v6.2.0.bin are downloaded from " +
                "https://huggingface.co/ggml-org/whisper-vad."),
        new ThirdPartyNotice(
            Id: "whisper-net",
            Component: "Whisper.net 1.9.1",
            License: "MIT",
            SourceUrl: "https://github.com/sandrohanea/whisper.net",
            LicenseUrl: "https://github.com/sandrohanea/whisper.net/blob/main/LICENSE",
            Notes:
                "Includes Whisper.net, Whisper.net.Runtime, Whisper.net.Runtime.Cuda12.Windows, " +
                "and Whisper.net.Runtime.Vulkan packages."),
        new ThirdPartyNotice(
            Id: "whisper-cpp",
            Component: "whisper.cpp",
            License: "MIT",
            SourceUrl: "https://github.com/ggerganov/whisper.cpp",
            LicenseUrl: "https://github.com/ggerganov/whisper.cpp/blob/master/LICENSE",
            Notes: "Native Whisper inference library wrapped by Whisper.net."),
        new ThirdPartyNotice(
            Id: "naudio",
            Component: "NAudio 2.2.1",
            License: "MIT",
            SourceUrl: "https://github.com/naudio/NAudio",
            LicenseUrl: "https://github.com/naudio/NAudio/blob/main/LICENSE",
            Notes:
                "Windows WASAPI audio capture library (includes NAudio.Asio, NAudio.Core, " +
                "NAudio.Midi, NAudio.Wasapi, NAudio.WinForms, and NAudio.WinMM)."),
        new ThirdPartyNotice(
            Id: "microsoft-extensions-ai-abstractions",
            Component: "Microsoft.Extensions.AI.Abstractions 10.2.0",
            License: "MIT",
            SourceUrl: "https://github.com/dotnet/extensions",
            LicenseUrl: "https://licenses.nuget.org/MIT",
            Notes:
                "Transitive dependency of Whisper.net 1.9.1 shipped alongside the application."),
        new ThirdPartyNotice(
            Id: "dotnet-runtime",
            Component: ".NET 10 runtime",
            License: "MIT",
            SourceUrl: "https://github.com/dotnet/runtime",
            LicenseUrl: "https://github.com/dotnet/runtime/blob/main/LICENSE.TXT",
            Notes: "Self-contained .NET runtime bundled with the win-x64 application."),
        new ThirdPartyNotice(
            Id: "nvidia-cuda-eula",
            Component: "NVIDIA CUDA 12 runtime (cudart, cuBLAS)",
            License: "NVIDIA CUDA Toolkit End User License Agreement (EULA)",
            SourceUrl: "https://docs.nvidia.com/cuda/eula/index.html",
            LicenseUrl: "https://docs.nvidia.com/cuda/eula/index.html",
            Notes:
                "Bundled runtime DLLs: cudart64_12.dll, cublas64_12.dll, cublasLt64_12.dll. " +
                "Distributed under the NVIDIA CUDA Toolkit EULA. The NVIDIA display driver (nvcuda.dll) " +
                "is not redistributed; users supply a compatible NVIDIA driver."),
        new ThirdPartyNotice(
            Id: "nvidia-cudnn-sla",
            Component: "NVIDIA cuDNN 9 runtime",
            License: "NVIDIA cuDNN Software License Agreement (SLA)",
            SourceUrl: "https://docs.nvidia.com/deeplearning/cudnn/latest/reference/eula.html",
            LicenseUrl: "https://docs.nvidia.com/deeplearning/cudnn/latest/reference/eula.html",
            Notes:
                "Bundled cuDNN 9 runtime DLLs (cudnn*_9.dll) distributed under the NVIDIA cuDNN SLA."),
    });

    /// <summary>
    /// Renders the notices manifest plus packaged NVIDIA license texts when present next to the
    /// app; otherwise the manifest's NVIDIA license links remain the fallback.
    /// </summary>
    public static string RenderText(string? licenseDirectory = null)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Murmur - THIRD-PARTY NOTICES");
        builder.AppendLine();
        foreach (var notice in All)
        {
            builder.AppendLine(notice.Component);
            builder.AppendLine("License: " + notice.License);
            builder.AppendLine(notice.Notes);
            builder.AppendLine("Source: " + notice.SourceUrl);
            builder.AppendLine("License text: " + notice.LicenseUrl);
            builder.AppendLine();
        }

        var directory = licenseDirectory ?? AppContext.BaseDirectory;
        foreach (var fileName in PackagedNvidiaLicenseFiles)
        {
            var path = Path.Combine(directory, fileName);
            string text;
            try
            {
                if (!File.Exists(path))
                    continue;
                text = File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            builder.AppendLine("=== Packaged license text: " + fileName + " ===");
            builder.AppendLine(text);
            builder.AppendLine();
        }

        return builder.ToString();
    }
}
