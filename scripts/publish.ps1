<#
.SYNOPSIS
Publishes stt self-contained for win-x64 into the fixed personal app folder.

.DESCRIPTION
Developer/personal publish helper. The default output folder keeps this script's v1 behavior.
For the distributable private early-release portable zip (bundled CUDA/cuDNN runtime DLLs,
licenses, THIRD-PARTY-NOTICES, README), use scripts\package.ps1 instead.
#>
param(
    [string]$Configuration = 'Release',
    [string]$Output = 'C:\Users\prate\apps\stt',
    [string]$Dotnet = 'C:\Users\prate\.dotnet\dotnet.exe'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Dotnet)) {
    $Dotnet = 'dotnet'
}

$project = Join-Path $PSScriptRoot '..\src\Stt\Stt.csproj'
& $Dotnet publish $project -c $Configuration -r win-x64 --self-contained true -o $Output
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

Write-Host "Published stt to $Output"
