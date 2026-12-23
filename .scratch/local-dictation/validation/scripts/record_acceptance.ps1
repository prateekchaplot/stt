# Record the real-mic acceptance corpus (ticket 08 recording kit).
#
# Records from the Windows default recording device (WAVE_MAPPER) to 16 kHz
# mono 16-bit PCM WAV under validation/audio/acceptance/ (local-only, no
# upload, gitignored). Reads the Written Form reference text from
# validation/references/acceptance/ for the user to read aloud.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts/record_acceptance.ps1 -DryRun
#   powershell -ExecutionPolicy Bypass -File scripts/record_acceptance.ps1 [-Clip ac01_command] [-Force] [-Seconds N]
param(
  [string]$Clip,
  [switch]$DryRun,
  [switch]$Force,
  [int]$Seconds = 0,
  [string]$Manifest,
  [string]$OutDir
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }
$validationRoot = Split-Path -Parent $PSScriptRoot
if (-not $Manifest) { $Manifest = Join-Path $validationRoot 'manifest\acceptance.json' }
if (-not $OutDir)   { $OutDir   = Join-Path $validationRoot 'audio\acceptance' }
$manifestPath = (Resolve-Path $Manifest).Path
$manifestDir = Split-Path -Parent $manifestPath
$manifestData = Get-Content -Raw -Encoding UTF8 $manifestPath | ConvertFrom-Json

$recorderCode = @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

public static class WinmmRecorder
{
    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    static extern int waveInOpen(out IntPtr hwi, int uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")]
    static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);
    [DllImport("winmm.dll")]
    static extern int waveInStart(IntPtr hwi);
    [DllImport("winmm.dll")]
    static extern int waveInStop(IntPtr hwi);
    [DllImport("winmm.dll")]
    static extern int waveInReset(IntPtr hwi);
    [DllImport("winmm.dll")]
    static extern int waveInClose(IntPtr hwi);
    [DllImport("winmm.dll")]
    static extern uint waveInGetNumDevs();

    public static int DeviceCount()
    {
        return (int)waveInGetNumDevs();
    }

    // Records from the default device for exactly `seconds` at 16 kHz mono 16-bit PCM.
    public static double RecordWav(string path, int seconds)
    {
        if (waveInGetNumDevs() == 0)
            throw new InvalidOperationException("No Windows recording device found.");

        var fmt = new WAVEFORMATEX
        {
            wFormatTag = 1,
            nChannels = 1,
            nSamplesPerSec = 16000,
            wBitsPerSample = 16,
            nBlockAlign = 2,
            nAvgBytesPerSec = 32000,
            cbSize = 0
        };
        int byteCapacity = seconds * 32000;
        IntPtr hwi = IntPtr.Zero;
        IntPtr pData = Marshal.AllocHGlobal(byteCapacity);
        IntPtr pHeader = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
        try
        {
            // Silence buffer so unread tail is deterministic.
            for (int i = 0; i < byteCapacity; i += 4096)
                Marshal.WriteByte(pData, i, 0);
            var hdr = new WAVEHDR
            {
                lpData = pData,
                dwBufferLength = (uint)byteCapacity,
                dwBytesRecorded = 0,
                dwUser = IntPtr.Zero,
                dwFlags = 0,
                dwLoops = 0,
                lpNext = IntPtr.Zero,
                reserved = IntPtr.Zero
            };
            Marshal.StructureToPtr(hdr, pHeader, false);
            IntPtr handle;
            int rc = waveInOpen(out handle, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
            if (rc != 0) throw new InvalidOperationException("waveInOpen failed: " + rc);
            hwi = handle;
            rc = waveInPrepareHeader(hwi, pHeader, (uint)Marshal.SizeOf(typeof(WAVEHDR)));
            if (rc != 0) throw new InvalidOperationException("waveInPrepareHeader failed: " + rc);
            rc = waveInAddBuffer(hwi, pHeader, (uint)Marshal.SizeOf(typeof(WAVEHDR)));
            if (rc != 0) throw new InvalidOperationException("waveInAddBuffer failed: " + rc);
            rc = waveInStart(hwi);
            if (rc != 0) throw new InvalidOperationException("waveInStart failed: " + rc);
            Thread.Sleep(seconds * 1000);
            waveInStop(hwi);
            waveInReset(hwi);
            var done = (WAVEHDR)Marshal.PtrToStructure(pHeader, typeof(WAVEHDR));
            waveInUnprepareHeader(hwi, pHeader, (uint)Marshal.SizeOf(typeof(WAVEHDR)));
            waveInClose(hwi);
            hwi = IntPtr.Zero;

            int dataLen = (int)Math.Min((uint)byteCapacity, done.dwBytesRecorded);
            if (dataLen <= 0) throw new InvalidOperationException("No audio data recorded.");
            byte[] data = new byte[dataLen];
            Marshal.Copy(pData, data, 0, dataLen);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataLen);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(16000);
                bw.Write(32000);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                bw.Write(dataLen);
                bw.Write(data);
            }
            return dataLen / 32000.0;
        }
        finally
        {
            if (hwi != IntPtr.Zero) { try { waveInClose(hwi); } catch { } }
            Marshal.FreeHGlobal(pHeader);
            Marshal.FreeHGlobal(pData);
        }
    }
}
'@
Add-Type -TypeDefinition $recorderCode

$clips = @($manifestData.clips)
if ($Clip) { $clips = @($clips | Where-Object { $_.name -eq $Clip }) }
if ($clips.Count -eq 0) { throw "No matching clip (name=$Clip) in $manifestPath" }

if ($DryRun) {
  Write-Host ("Recording device count: {0}" -f [WinmmRecorder]::DeviceCount())
  foreach ($c in $clips) {
    $refText = ''
    if ($c.reference_file) {
      $rp = Join-Path $manifestDir $c.reference_file
      if (Test-Path $rp) { $refText = [IO.File]::ReadAllText($rp, [Text.Encoding]::UTF8).Trim() }
    }
    $clipSeconds = if ($Seconds -gt 0) { $Seconds } else { [int]$c.record_seconds }
    Write-Host ("{0} [{1}] {2}s -> {3}" -f $c.name, $c.category, $clipSeconds, (Join-Path $OutDir ($c.name + '.wav')))
    if ($c.expected_no_speech) { Write-Host "  (no-speech: remain silent)" }
    else { Write-Host ("  {0}" -f $refText) }
  }
  Write-Host 'Dry run only; nothing recorded.'
  exit 0
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
foreach ($c in $clips) {
  $outPath = Join-Path $OutDir ($c.name + '.wav')
  if ((Test-Path $outPath) -and -not $Force) {
    Write-Host ("skip {0}: exists (use -Force to overwrite)" -f $c.name)
    continue
  }
  $clipSeconds = if ($Seconds -gt 0) { $Seconds } else { [int]$c.record_seconds }
  $refText = ''
  if ($c.reference_file) {
    $rp = Join-Path $manifestDir $c.reference_file
    if (Test-Path $rp) { $refText = [IO.File]::ReadAllText($rp, [Text.Encoding]::UTF8).Trim() }
  }
  Write-Host ""
  Write-Host ("=== {0} [{1}] ({2} seconds) ===" -f $c.name, $c.category, $clipSeconds)
  if ($c.expected_no_speech) {
    Write-Host "Remain completely silent from the moment recording starts."
  } else {
    Write-Host "Read this aloud (Written Form):"
    Write-Host $refText
    if ($c.category -eq 'trailing-silence') {
      Write-Host "After finishing, stay silent for at least 5 seconds before recording stops."
    }
  }
  Write-Host "Recording starts NOW for $clipSeconds seconds..."
  $recorded = [WinmmRecorder]::RecordWav($outPath, $clipSeconds)
  Write-Host ("Saved {0} ({1:F2}s)" -f $outPath, $recorded)
  if ($c.min_duration_s -and $recorded -lt [double]$c.min_duration_s) {
    Write-Warning ("{0}: {1:F2}s is below min_duration_s {2}" -f $c.name, $recorded, $c.min_duration_s)
  }
  if ($c.max_duration_s -and $recorded -gt [double]$c.max_duration_s) {
    Write-Warning ("{0}: {1:F2}s is above max_duration_s {2}" -f $c.name, $recorded, $c.max_duration_s)
  }
}
Write-Host "Acceptance recording pass complete."
