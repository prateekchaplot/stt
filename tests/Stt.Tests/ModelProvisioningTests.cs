using Stt.Backend;
using Stt.Models;

namespace Stt.Tests;

public sealed class ModelProvisioningTests
{
    private const string ModelUrl = "https://example.test/models/ggml-test-model.bin";

    [Fact]
    public void Construction_starts_no_download_and_makes_no_network_request()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var source = new FakeDownloadSource();
        var disk = new FakeDiskSpaceProbe();

        using var service = new ModelProvisioningService(
            paths, source, disk, new RecordingLog(), options: null, vadArtifact: ModelTestData.VadArtifact());

        Assert.Empty(source.RequestedUrls);
        Assert.Empty(disk.QueriedDirectories);
        Assert.False(Directory.Exists(paths.ModelsDirectory));
    }

    [Fact]
    public async Task Preflight_insufficient_disk_fails_before_network_and_leaves_no_files()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.ServeText(entry.DownloadUrl, "abc");
        source.ServeText(vad.DownloadUrl, "vad!");
        var disk = new FakeDiskSpaceProbe
        {
            FreeBytes = entry.ExactBytes + vad.ExactBytes - 1,
        };
        var log = new RecordingLog();

        using var service = new ModelProvisioningService(paths, source, disk, log, options: null, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Failed, result.Status);
        Assert.NotNull(result.Error);
        Assert.Equal(ModelProvisioningErrorKind.InsufficientDisk, result.Error!.Kind);
        Assert.Empty(source.RequestedUrls);
        Assert.Equal(new[] { paths.ModelsDirectory }, disk.QueriedDirectories);
        Assert.False(File.Exists(entry.LocalPath(paths.ModelsDirectory)));
        Assert.False(Directory.Exists(paths.ModelsDirectory) &&
                     Directory.GetFiles(paths.ModelsDirectory).Length > 0);
        Assert.True(log.Contains("insufficient disk"));
    }

    [Fact]
    public async Task Explicit_download_installs_model_and_shared_silero_vad_with_progress_and_verification()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.ServeText(entry.DownloadUrl, "abc");
        source.ServeText(vad.DownloadUrl, "vad!");
        var disk = new FakeDiskSpaceProbe();
        var progress = new RecordingProgress();
        var log = new RecordingLog();

        using var service = new ModelProvisioningService(paths, source, disk, log, options: null, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry, progress);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.Null(result.Error);
        var expectedModelPath = Path.GetFullPath(entry.LocalPath(paths.ModelsDirectory));
        var expectedVadPath = Path.GetFullPath(vad.LocalPath(paths.ModelsDirectory));
        Assert.Equal(expectedModelPath, result.ModelPath);
        Assert.Equal(expectedVadPath, result.VadPath);
        Assert.Equal("abc", File.ReadAllText(expectedModelPath));
        Assert.Equal("vad!", File.ReadAllText(expectedVadPath));
        Assert.Equal(new[] { entry.DownloadUrl, vad.DownloadUrl }, source.RequestedUrls);
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory, "*.part"));

        Assert.Contains(progress.Items, p =>
            p.Artifact == ModelProvisioningArtifact.TranscriptionModel &&
            p.Stage == ModelProvisioningStage.Downloading &&
            p.FileName == entry.FileName &&
            p.BytesReceived == entry.ExactBytes &&
            p.TotalBytes == entry.ExactBytes);
        Assert.Contains(progress.Items, p =>
            p.Artifact == ModelProvisioningArtifact.TranscriptionModel &&
            p.Stage == ModelProvisioningStage.Verifying);
        Assert.Contains(progress.Items, p =>
            p.Artifact == ModelProvisioningArtifact.SileroVad &&
            p.Stage == ModelProvisioningStage.Downloading &&
            p.BytesReceived == vad.ExactBytes &&
            p.TotalBytes == vad.ExactBytes);
        Assert.Contains(progress.Items, p =>
            p.Artifact == ModelProvisioningArtifact.SileroVad &&
            p.Stage == ModelProvisioningStage.Verifying);
        Assert.All(progress.Items, p =>
        {
            Assert.InRange(p.BytesReceived, 0, p.TotalBytes);
            Assert.InRange(p.Fraction, 0d, 1d);
        });
        Assert.True(log.Contains("installed"));
    }

    [Fact]
    public async Task Progress_reports_are_throttled_for_large_payloads_and_include_completion()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var payload = new byte[10 * 1024 * 1024];
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
        var entry = ModelCatalog.Fp16Entry with
        {
            Id = "large-payload",
            DisplayName = "large payload",
            FileName = "ggml-large-payload.bin",
            DownloadUrl = new Uri("https://example.test/models/ggml-large-payload.bin"),
            ExactBytes = payload.LongLength,
            Sha256 = sha,
        };
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.Serve(entry.DownloadUrl, payload);
        source.ServeText(vad.DownloadUrl, "vad!");
        var progress = new RecordingProgress();
        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);

        var result = await service.ProvisionAsync(entry, progress);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        var modelProgress = progress.Items
            .Where(p => p.Artifact == ModelProvisioningArtifact.TranscriptionModel &&
                        p.Stage == ModelProvisioningStage.Downloading)
            .ToArray();
        Assert.InRange(modelProgress.Length, 2, 105);
        Assert.Contains(modelProgress, p => p.BytesReceived == entry.ExactBytes);
    }

    [Fact]
    public async Task Hash_mismatch_deletes_partial_returns_typed_error_and_can_be_retried()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.ServeText(entry.DownloadUrl, "abd");
        source.ServeText(vad.DownloadUrl, "vad!");
        var log = new RecordingLog();

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), log, options: null, vadArtifact: vad);
        var first = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Failed, first.Status);
        Assert.NotNull(first.Error);
        Assert.Equal(ModelProvisioningErrorKind.HashMismatch, first.Error!.Kind);
        Assert.Equal(new[] { entry.DownloadUrl }, source.RequestedUrls);
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory));
        Assert.True(log.Contains("hash mismatch"));

        source.ServeText(entry.DownloadUrl, "abc");
        var retry = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Installed, retry.Status);
        Assert.Null(retry.Error);
        Assert.Equal("abc", File.ReadAllText(entry.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("vad!", File.ReadAllText(vad.LocalPath(paths.ModelsDirectory)));
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory, "*.part"));
    }

    [Fact]
    public async Task Size_mismatch_is_rejected_and_deletes_partial_without_installing()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.ServeText(entry.DownloadUrl, "abcd");
        source.ServeText(vad.DownloadUrl, "vad!");

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Failed, result.Status);
        Assert.Equal(ModelProvisioningErrorKind.SizeMismatch, result.Error!.Kind);
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory));
        Assert.Equal(new[] { entry.DownloadUrl }, source.RequestedUrls);
    }

    [Fact]
    public async Task Cancellation_during_download_cleans_partial_and_does_not_install()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abcdef", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.Serve(entry.DownloadUrl, _ => Task.FromResult<Stream>(new BlockingDownloadStream("abc")));
        source.ServeText(vad.DownloadUrl, "vad!");
        var progress = new RecordingProgress();
        var firstProgress = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        progress.OnReport = p =>
        {
            if (p.Stage == ModelProvisioningStage.Downloading &&
                p.Artifact == ModelProvisioningArtifact.TranscriptionModel &&
                p.BytesReceived > 0)
            {
                firstProgress.TrySetResult();
            }
        };

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        using var cts = new CancellationTokenSource();
        var download = service.ProvisionAsync(entry, progress, cts.Token);

        await firstProgress.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var modelPath = Path.GetFullPath(entry.LocalPath(paths.ModelsDirectory));
        Assert.True(File.Exists(modelPath + ".part"));
        cts.Cancel();
        var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.Null(result.Error);
        Assert.False(File.Exists(modelPath));
        Assert.False(File.Exists(modelPath + ".part"));
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory));
        Assert.Equal(new[] { entry.DownloadUrl }, source.RequestedUrls);
    }

    [Fact]
    public async Task Pre_cancelled_request_makes_no_network_call_and_leaves_no_files()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await service.ProvisionAsync(entry, cancellationToken: cts.Token);

        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.Empty(source.RequestedUrls);
        Assert.False(Directory.Exists(paths.ModelsDirectory) &&
                     Directory.GetFiles(paths.ModelsDirectory).Length > 0);
    }

    [Fact]
    public async Task Closing_service_cancels_active_download_cleans_partial_and_blocks_later_downloads()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abcdef", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.Serve(entry.DownloadUrl, _ => Task.FromResult<Stream>(new BlockingDownloadStream("abc")));
        source.ServeText(vad.DownloadUrl, "vad!");
        var progress = new RecordingProgress();
        var firstProgress = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        progress.OnReport = p =>
        {
            if (p.Stage == ModelProvisioningStage.Downloading && p.BytesReceived > 0)
                firstProgress.TrySetResult();
        };

        var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        var download = service.ProvisionAsync(entry, progress);

        await firstProgress.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await service.CloseAsync();
        var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory));

        var afterClose = await service.ProvisionAsync(entry);
        Assert.Equal(ModelProvisioningStatus.Failed, afterClose.Status);
        Assert.Equal(ModelProvisioningErrorKind.Disposed, afterClose.Error!.Kind);
        Assert.Equal(new[] { entry.DownloadUrl }, source.RequestedUrls);
        await service.CloseAsync();
        service.Dispose();
    }

    [Fact]
    public async Task Disposing_service_cancels_active_download_and_cleans_partial()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abcdef", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.Serve(entry.DownloadUrl, _ => Task.FromResult<Stream>(new BlockingDownloadStream("abc")));
        source.ServeText(vad.DownloadUrl, "vad!");
        var progress = new RecordingProgress();
        var firstProgress = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        progress.OnReport = p =>
        {
            if (p.Stage == ModelProvisioningStage.Downloading && p.BytesReceived > 0)
                firstProgress.TrySetResult();
        };

        var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        var download = service.ProvisionAsync(entry, progress);

        await firstProgress.Task.WaitAsync(TimeSpan.FromSeconds(5));
        service.Dispose();
        var result = await download.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ModelProvisioningStatus.Cancelled, result.Status);
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory));
        Assert.Equal(new[] { entry.DownloadUrl }, source.RequestedUrls);
    }

    [Fact]
    public async Task Transient_network_failure_retries_when_configured_then_installs()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        var attempts = 0;
        source.Serve(entry.DownloadUrl, _ =>
        {
            attempts++;
            if (attempts == 1)
                throw new HttpRequestException("transient");
            return Task.FromResult<Stream>(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("abc")));
        });
        source.ServeText(vad.DownloadUrl, "vad!");
        var options = new ModelProvisioningOptions { MaxNetworkAttempts = 2 };

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.Equal(2, attempts);
        Assert.Equal("abc", File.ReadAllText(entry.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("vad!", File.ReadAllText(vad.LocalPath(paths.ModelsDirectory)));
        Assert.Empty(Directory.GetFiles(paths.ModelsDirectory, "*.part"));
    }

    [Fact]
    public async Task Network_failure_returns_typed_error_cleans_partial_and_exhausts_attempts()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.Serve(entry.DownloadUrl, _ => throw new HttpRequestException("offline"));
        source.ServeText(vad.DownloadUrl, "vad!");
        var options = new ModelProvisioningOptions { MaxNetworkAttempts = 2 };

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Failed, result.Status);
        Assert.Equal(ModelProvisioningErrorKind.NetworkError, result.Error!.Kind);
        Assert.Equal(2, source.OpenCalls);
        Assert.Empty(File.Exists(entry.LocalPath(paths.ModelsDirectory))
            ? Directory.GetFiles(paths.ModelsDirectory)
            : Array.Empty<string>());
    }

    [Fact]
    public async Task Repair_path_downloads_only_missing_silero_vad_when_model_already_exists()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(entry.LocalPath(paths.ModelsDirectory), "abc");
        var source = new FakeDownloadSource();
        source.ServeText(entry.DownloadUrl, "abc");
        source.ServeText(vad.DownloadUrl, "vad!");

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.Installed, result.Status);
        Assert.Equal(new[] { vad.DownloadUrl }, source.RequestedUrls);
        Assert.Equal("abc", File.ReadAllText(entry.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("vad!", File.ReadAllText(vad.LocalPath(paths.ModelsDirectory)));
    }

    [Fact]
    public async Task Already_installed_model_and_vad_returns_already_installed_without_network_or_disk_query()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var entry = ModelTestData.Entry("test-model", "ggml-test-model.bin", "abc", ModelUrl);
        var vad = ModelTestData.VadArtifact("vad!");
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(entry.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        var source = new FakeDownloadSource();
        var disk = new FakeDiskSpaceProbe();

        using var service = new ModelProvisioningService(
            paths, source, disk, new RecordingLog(), options: null, vadArtifact: vad);
        var result = await service.ProvisionAsync(entry);

        Assert.Equal(ModelProvisioningStatus.AlreadyInstalled, result.Status);
        Assert.Null(result.Error);
        Assert.Empty(source.RequestedUrls);
        Assert.Empty(disk.QueriedDirectories);
        Assert.Equal("abc", File.ReadAllText(entry.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("vad!", File.ReadAllText(vad.LocalPath(paths.ModelsDirectory)));
    }

    [Fact]
    public async Task Multiple_models_coexist_and_reuse_the_shared_silero_vad_sibling()
    {
        using var temp = new TempDirectory();
        var paths = AppPaths.ForRoot(temp.Path);
        var first = ModelTestData.Entry("test-fp16", "ggml-test-fp16.bin", "abc", ModelUrl);
        var second = ModelTestData.Entry(
            "test-q8", "ggml-test-q8.bin", "q8-data", "https://example.test/models/ggml-q8.bin");
        var vad = ModelTestData.VadArtifact("vad!");
        var source = new FakeDownloadSource();
        source.ServeText(first.DownloadUrl, "abc");
        source.ServeText(second.DownloadUrl, "q8-data");
        source.ServeText(vad.DownloadUrl, "vad!");

        using var service = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), new RecordingLog(), options: null, vadArtifact: vad);
        var firstResult = await service.ProvisionAsync(first);
        Assert.Equal(ModelProvisioningStatus.Installed, firstResult.Status);
        Assert.Equal(new[] { first.DownloadUrl, vad.DownloadUrl }, source.RequestedUrls);

        var secondResult = await service.ProvisionAsync(second);

        Assert.Equal(ModelProvisioningStatus.Installed, secondResult.Status);
        Assert.Equal(
            new[] { first.DownloadUrl, vad.DownloadUrl, second.DownloadUrl },
            source.RequestedUrls);
        Assert.Equal("abc", File.ReadAllText(first.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("q8-data", File.ReadAllText(second.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("vad!", File.ReadAllText(vad.LocalPath(paths.ModelsDirectory)));
    }

    [Fact]
    public void Pinned_silero_vad_artifact_matches_v1_spec_url_bytes_sha_and_filename()
    {
        Assert.Equal("ggml-silero-v6.2.0.bin", SileroVadArtifact.FileName);
        Assert.Equal(VadModelLocator.FileName, SileroVadArtifact.FileName);
        Assert.Equal(
            "https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin",
            SileroVadArtifact.DownloadUrl.AbsoluteUri);
        Assert.Equal(885_098L, SileroVadArtifact.ExactBytes);
        Assert.Equal(
            "2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987",
            SileroVadArtifact.Sha256);
        Assert.Equal(SileroVadArtifact.FileName, SileroVadArtifact.Artifact.FileName);
        Assert.Equal(SileroVadArtifact.ExactBytes, SileroVadArtifact.Artifact.ExactBytes);
    }
}
