<#
.SYNOPSIS
Builds the private early-release portable zip of Murmur with bundled CUDA/cuDNN runtime DLLs and notices.

.DESCRIPTION
Publishes Murmur self-contained for win-x64, verifies and copies the pinned CUDA 12 / cuDNN 9 runtime
DLLs from packaging\cuda-runtime.json next to murmur.exe (never a driver DLL such as nvcuda.dll),
copies THIRD-PARTY-NOTICES.txt, the NVIDIA license texts, and packaging\README.md (as README.md), validates the staged
package, and writes dist\murmur-<version>-win-x64.zip with a top-level murmur-<version>-win-x64 folder.

.PARAMETER CudaRuntimeDirectory
Directory containing the pinned CUDA/cuDNN runtime DLLs. Default C:\Users\prate\cuda12-runtime\bin.

.EXAMPLE
powershell -File scripts\package.ps1
#>
param(
    [string]$Configuration = 'Release',
    [string]$DistDirectory = (Join-Path $PSScriptRoot '..\dist'),
    [string]$CudaRuntimeDirectory = 'C:\Users\prate\cuda12-runtime\bin',
    [string]$Dotnet = 'C:\Users\prate\.dotnet\dotnet.exe'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Dotnet)) {
    $Dotnet = 'dotnet'
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $repoRoot 'src\Stt\Stt.csproj'
$manifestPath = Join-Path $repoRoot 'packaging\cuda-runtime.json'
$noticesSource = Join-Path $repoRoot 'packaging\THIRD-PARTY-NOTICES.txt'
$cudaEulaSource = Join-Path $repoRoot 'packaging\licenses\NVIDIA-CUDA-EULA.txt'
$cudnnSlaSource = Join-Path $repoRoot 'packaging\licenses\NVIDIA-cuDNN-SLA.txt'
$readmeSource = Join-Path $repoRoot 'packaging\README.md'

function Fail([string]$Message) {
    throw "package: $Message"
}

$projectXml = [xml](Get-Content -LiteralPath $project -Raw)
$versionNode = $projectXml.SelectSingleNode('/Project/PropertyGroup/Version')
if ($null -eq $versionNode -or [string]::IsNullOrWhiteSpace($versionNode.InnerText)) {
    Fail "missing <Version> in $project"
}
$version = $versionNode.InnerText.Trim()

if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    Fail "missing pinned runtime manifest: $manifestPath"
}
if (-not (Test-Path -LiteralPath $CudaRuntimeDirectory -PathType Container)) {
    Fail "CUDA runtime directory not found: $CudaRuntimeDirectory"
}

$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$pinnedFiles = @($manifest.files)
$forbiddenFiles = @($manifest.forbidden)
if ($pinnedFiles.Count -eq 0) {
    Fail 'pinned runtime manifest has no files'
}
if ($forbiddenFiles.Count -eq 0) {
    Fail 'pinned runtime manifest has no forbidden driver files list'
}

foreach ($pinned in $pinnedFiles) {
    $name = [string]$pinned.name
    $source = Join-Path $CudaRuntimeDirectory $name
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
        Fail "missing pinned runtime DLL: $source"
    }

    $length = (Get-Item -LiteralPath $source).Length
    if ($length -ne [long]$pinned.bytes) {
        Fail "size mismatch for $name`: expected $($pinned.bytes), got $length"
    }

    $hash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne ([string]$pinned.sha256).ToLowerInvariant()) {
        Fail "SHA-256 mismatch for $name`: expected $($pinned.sha256), got $hash"
    }
}

foreach ($requiredSource in @($noticesSource, $cudaEulaSource, $cudnnSlaSource, $readmeSource)) {
    if (-not (Test-Path -LiteralPath $requiredSource -PathType Leaf)) {
        Fail "missing packaging input: $requiredSource"
    }
}

$distDir = [System.IO.Path]::GetFullPath($DistDirectory)
$stageName = "murmur-$version-win-x64"
$stageDir = Join-Path $distDir $stageName
$zipPath = Join-Path $distDir "$stageName.zip"

if (-not (Test-Path -LiteralPath $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}
if (Test-Path -LiteralPath $stageDir) {
    Remove-Item -LiteralPath $stageDir -Recurse -Force
}
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

Write-Host "Publishing Murmur $version self-contained win-x64 to $stageDir"
& $Dotnet publish $project -c $Configuration -r win-x64 --self-contained true -o $stageDir
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

foreach ($pinned in $pinnedFiles) {
    $name = [string]$pinned.name
    Copy-Item -LiteralPath (Join-Path $CudaRuntimeDirectory $name) -Destination (Join-Path $stageDir $name) -Force
}
Copy-Item -LiteralPath $noticesSource -Destination (Join-Path $stageDir 'THIRD-PARTY-NOTICES.txt') -Force
Copy-Item -LiteralPath $cudaEulaSource -Destination (Join-Path $stageDir 'LICENSE-NVIDIA-CUDA-EULA.txt') -Force
Copy-Item -LiteralPath $cudnnSlaSource -Destination (Join-Path $stageDir 'LICENSE-NVIDIA-CUDNN-SLA.txt') -Force
Copy-Item -LiteralPath $readmeSource -Destination (Join-Path $stageDir 'README.md') -Force

$requiredStageFiles = @(
    'murmur.exe',
    'murmur.dll',
    'THIRD-PARTY-NOTICES.txt',
    'LICENSE-NVIDIA-CUDA-EULA.txt',
    'LICENSE-NVIDIA-CUDNN-SLA.txt',
    'README.md',
    'runtimes\win-x64\whisper.dll',
    'runtimes\cuda12\win-x64\whisper.dll',
    'runtimes\vulkan\win-x64\whisper.dll'
) + @($pinnedFiles | ForEach-Object { [string]$_.name })

foreach ($relative in $requiredStageFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $stageDir $relative) -PathType Leaf)) {
        Fail "staged package missing required file: $relative"
    }
}

$excludedStageDirectories = @(
    'runtimes\vulkan\linux-x64',
    'runtimes\win-arm64',
    'runtimes\win-x86'
)

foreach ($relative in $excludedStageDirectories) {
    if (Test-Path -LiteralPath (Join-Path $stageDir $relative)) {
        Fail "staged package contains excluded runtime directory: $relative"
    }
}

foreach ($file in Get-ChildItem -LiteralPath $stageDir -Recurse -File) {
    foreach ($forbidden in $forbiddenFiles) {
        if ([string]::Equals($file.Name, [string]$forbidden, [System.StringComparison]::OrdinalIgnoreCase)) {
            Fail "staged package contains forbidden driver file: $($file.FullName)"
        }
    }
}

foreach ($pinned in $pinnedFiles) {
    $name = [string]$pinned.name
    $hash = (Get-FileHash -LiteralPath (Join-Path $stageDir $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne ([string]$pinned.sha256).ToLowerInvariant()) {
        Fail "staged runtime DLL SHA-256 mismatch: $name"
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stageDir,
    $zipPath,
    [System.IO.Compression.CompressionLevel]::Fastest,
    $true)

$zip = Get-Item -LiteralPath $zipPath
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "Packaged $stageName"
Write-Host "  folder: $stageDir"
Write-Host "  zip:    $zipPath ($([Math]::Round($zip.Length / 1MB, 1)) MB)"
Write-Host "  zip SHA-256: $zipHash"
