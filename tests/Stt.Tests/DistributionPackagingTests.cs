using System.Text.Json;
using System.Xml.Linq;
using Stt.Hardware;
using Stt.Notices;

namespace Stt.Tests;

public sealed class DistributionPackagingTests
{
    private static string RepoFile(params string[] parts) => RepoPaths.FilePath(parts);

    [Fact]
    public void Cuda_runtime_manifest_pins_required_cuda12_and_cudnn9_runtime_without_driver()
    {
        var path = RepoFile("packaging", "cuda-runtime.json");
        Assert.True(File.Exists(path), $"missing pinned CUDA runtime manifest: {path}");

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        Assert.Contains("CUDA 12", root.GetProperty("runtime").GetString(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cuDNN 9", root.GetProperty("runtime").GetString(), StringComparison.OrdinalIgnoreCase);

        var forbidden = root.GetProperty("forbidden").EnumerateArray()
            .Select(element => element.GetString()!)
            .ToArray();
        Assert.Contains("nvcuda.dll", forbidden, StringComparer.OrdinalIgnoreCase);

        var files = root.GetProperty("files").EnumerateArray()
            .Select(element => new
            {
                Name = element.GetProperty("name").GetString()!,
                Component = element.GetProperty("component").GetString()!,
                Version = element.GetProperty("version").GetString()!,
                Bytes = element.GetProperty("bytes").GetInt64(),
                Sha256 = element.GetProperty("sha256").GetString()!,
            })
            .ToArray();

        Assert.Equal(CudaRuntimeFiles.Required, files.Select(file => file.Name));
        Assert.DoesNotContain(files, file => file.Name.Contains("nvcuda", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(files, file => file.Name.Contains("nvblas", StringComparison.OrdinalIgnoreCase));
        Assert.All(files, file =>
        {
            Assert.True(file.Bytes > 0, $"{file.Name} bytes must be pinned.");
            Assert.Equal(64, file.Sha256.Length);
            Assert.True(file.Sha256.All(char.IsAsciiHexDigit), $"{file.Name} sha256 must be hex.");
            Assert.Contains(file.Component, new[] { "cuda", "cudnn" });
            Assert.False(string.IsNullOrWhiteSpace(file.Version));
        });

        Assert.Contains(files, file =>
            file.Name == "cudart64_12.dll" &&
            file.Component == "cuda" &&
            file.Version.StartsWith("12.", StringComparison.Ordinal));
        Assert.Contains(files, file =>
            file.Name == "cublas64_12.dll" &&
            file.Component == "cuda" &&
            file.Version.StartsWith("12.", StringComparison.Ordinal));
        Assert.Contains(files, file =>
            file.Name == "cublasLt64_12.dll" &&
            file.Component == "cuda" &&
            file.Version.StartsWith("12.", StringComparison.Ordinal));
        Assert.Contains(files, file =>
            file.Name == "cudnn64_9.dll" &&
            file.Component == "cudnn" &&
            file.Version.StartsWith("9.", StringComparison.Ordinal));
        Assert.All(files.Where(file => file.Component == "cudnn"), file =>
        {
            Assert.Contains("9", file.Name);
            Assert.StartsWith("9.", file.Version, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Packaging_notices_file_matches_the_in_app_third_party_manifest()
    {
        var path = RepoFile("packaging", "THIRD-PARTY-NOTICES.txt");
        Assert.True(File.Exists(path), $"missing packaged notices file: {path}");

        var fileText = Normalize(File.ReadAllText(path));
        var manifestText = Normalize(ThirdPartyNotices.RenderText());
        Assert.Equal(manifestText, fileText);
    }

    [Fact]
    public void Bundled_nvidia_license_texts_are_present_and_complete()
    {
        var cudaPath = RepoFile("packaging", "licenses", "NVIDIA-CUDA-EULA.txt");
        var cudnnPath = RepoFile("packaging", "licenses", "NVIDIA-cuDNN-SLA.txt");
        Assert.True(File.Exists(cudaPath), $"missing bundled CUDA EULA text: {cudaPath}");
        Assert.True(File.Exists(cudnnPath), $"missing bundled cuDNN SLA text: {cudnnPath}");

        var cuda = File.ReadAllText(cudaPath);
        Assert.True(cuda.Length > 50_000, "CUDA EULA text is unexpectedly short.");
        Assert.Contains("End User License Agreement", cuda);
        Assert.Contains("CUDA Toolkit Supplement", cuda);
        Assert.Contains("Attachment A", cuda);
        Assert.Contains("cublas.dll", cuda);
        Assert.Contains("NVIDIA Corporation", cuda);

        var cudnn = File.ReadAllText(cudnnPath);
        Assert.True(cudnn.Length > 10_000, "cuDNN SLA text is unexpectedly short.");
        Assert.Contains("LICENSE AGREEMENT FOR NVIDIA SOFTWARE DEVELOPMENT KITS", cudnn);
        Assert.Contains("cuDNN SUPPLEMENT", cudnn);
        Assert.Contains("runtime files .so and .dll", cudnn);
        Assert.Contains("February 22, 2022", cudnn);
        Assert.Contains("nvidia-compute-license-questions@nvidia.com", cudnn);

        foreach (var text in new[] { cuda, cudnn })
        {
            Assert.DoesNotContain("Is this page helpful?", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PLACEHOLDER", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Project_version_is_major_minor_and_derives_package_name_with_four_part_internal_metadata()
    {
        var project = XDocument.Load(RepoFile("src", "Stt", "Stt.csproj"));
        var version = project.Root?
            .Elements("PropertyGroup")
            .Elements("Version")
            .Select(element => element.Value.Trim())
            .Single();
        Assert.Equal("1.2", version);

        var assemblyName = project.Root?
            .Elements("PropertyGroup")
            .Elements("AssemblyName")
            .Select(element => element.Value.Trim())
            .Single();
        Assert.Equal("murmur", assemblyName);

        var script = File.ReadAllText(RepoFile("scripts", "package.ps1"));
        Assert.Contains("/Project/PropertyGroup/Version", script);
        Assert.Contains("murmur-$version-win-x64", script);

        var manifest = XDocument.Load(RepoFile("src", "Stt", "app.manifest"));
        var assemblyIdentity = manifest.Root?
            .Elements()
            .First(element => element.Name.LocalName == "assemblyIdentity");
        Assert.Equal("1.2.0.0", assemblyIdentity?.Attribute("version")?.Value);
        Assert.Equal("murmur.app", assemblyIdentity?.Attribute("name")?.Value);

        var assemblyVersion = typeof(Stt.Formatting.AppVersion).Assembly.GetName().Version;
        Assert.NotNull(assemblyVersion);
        Assert.True(assemblyVersion!.Build >= 0 && assemblyVersion.Revision >= 0);
        Assert.Equal(version, $"{assemblyVersion.Major}.{assemblyVersion.Minor}");
    }

    [Fact]
    public void Package_script_publishes_portable_zip_with_runtime_licenses_notices_and_readme()
    {
        var path = RepoFile("scripts", "package.ps1");
        Assert.True(File.Exists(path), $"missing package script: {path}");
        var script = File.ReadAllText(path);

        Assert.Contains("murmur.exe", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("murmur.dll", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("win-x64", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("--self-contained", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cuda-runtime.json", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("THIRD-PARTY-NOTICES.txt", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NVIDIA-CUDA-EULA.txt", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NVIDIA-cuDNN-SLA.txt", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("packaging\\README.md", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("README.md", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(".zip", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CreateFromDirectory", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Get-FileHash", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"runtimes\vulkan\linux-x64", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"runtimes\win-arm64", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"runtimes\win-x86", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("excluded runtime directory", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Publish_script_keeps_personal_self_contained_publish_and_points_to_packaging()
    {
        var path = RepoFile("scripts", "publish.ps1");
        var script = File.ReadAllText(path);

        Assert.Contains("--self-contained", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("win-x64", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"C:\Users\prate\apps\murmur", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("package.ps1", script, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Readme_documents_private_early_release_requirements_warnings_updates_and_data_survival()
    {
        var packagedReadme = File.ReadAllText(RepoFile("packaging", "README.md"));
        var repoReadme = File.ReadAllText(RepoFile("README.md"));

        Assert.Contains("Windows 11", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("x64", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NVIDIA", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("driver", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SmartScreen", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Smart App Control", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unsigned", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("private early release", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("manual update", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("replace", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("app folder", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%LOCALAPPDATA%\murmur\", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("THIRD-PARTY-NOTICES.txt", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LICENSE-NVIDIA-CUDA-EULA.txt", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LICENSE-NVIDIA-CUDNN-SLA.txt", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("installer", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("code signing", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("updater", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("deferred", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("network", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("provisioning", packagedReadme, StringComparison.OrdinalIgnoreCase);

        Assert.DoesNotContain("src/Stt/", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("docs/adr/", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("packaging/", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("package.ps1", packagedReadme, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GLOSSARY.md", packagedReadme, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("package.ps1", repoReadme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("packaging/README.md", repoReadme, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Distribution_output_is_ignored_by_git()
    {
        var gitignore = File.ReadAllText(RepoFile(".gitignore"));
        Assert.Contains("dist/", gitignore);
    }

    [Fact]
    public void Runtime_data_directory_stays_outside_any_app_folder_replacement()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var paths = AppPaths.ForRoot(Path.Combine(localAppData, "murmur"));
        var appFolder = Path.Combine(localAppData, "apps", "murmur");

        Assert.False(paths.DataDirectory.StartsWith(appFolder, StringComparison.OrdinalIgnoreCase));
        Assert.False(paths.ModelsDirectory.StartsWith(appFolder, StringComparison.OrdinalIgnoreCase));
        Assert.False(paths.VocabularyPath.StartsWith(appFolder, StringComparison.OrdinalIgnoreCase));
        Assert.False(paths.LogsDirectory.StartsWith(appFolder, StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
}
