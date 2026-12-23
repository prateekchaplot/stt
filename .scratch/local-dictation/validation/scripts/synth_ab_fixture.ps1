# Synthesize the A/B long-fixture TTS clip (>=120 s) from the ac06_long Written
# Form reference, for the three-arm prompt/carry runner dry run before the
# real-mic acceptance corpus is recorded.
#
# Audio: validation/audio/ab/ab_long.wav (local-only, not committed)
# Reference: validation/references/acceptance/ac06_long.txt (shared, checked in)
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts/synth_ab_fixture.ps1
param(
  [string]$RefFile,
  [string]$OutFile,
  [int]$Rate = -4
)
$ErrorActionPreference = 'Stop'
$validationRoot = Split-Path -Parent $PSScriptRoot
if (-not $RefFile) { $RefFile = Join-Path $validationRoot 'references\acceptance\ac06_long.txt' }
if (-not $OutFile) { $OutFile = Join-Path $validationRoot 'audio\ab\ab_long.wav' }
if (-not (Test-Path $RefFile)) { throw "reference not found: $RefFile" }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $OutFile) | Out-Null

$text = [IO.File]::ReadAllText($RefFile, [Text.Encoding]::UTF8).Trim()
$dll = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech' -Recurse -Filter *.dll |
  Select-Object -First 1 -ExpandProperty FullName
if (-not $dll) { throw 'System.Speech assembly not found' }
[void][Reflection.Assembly]::LoadFrom($dll)
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(
  16000,
  [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,
  [System.Speech.AudioFormat.AudioChannel]::Mono)
$synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
$synth.Rate = $Rate
$synth.SetOutputToWaveFile($OutFile, $fmt)
$synth.Speak($text)
$synth.Dispose()

# Read duration from the WAV data chunk (chunks may include extra metadata).
$bytes = [IO.File]::ReadAllBytes($OutFile)
$pos = 12
$dataSize = 0
while ($pos + 8 -le $bytes.Length) {
  $id = [Text.Encoding]::ASCII.GetString($bytes, $pos, 4)
  $size = [BitConverter]::ToInt32($bytes, $pos + 4)
  if ($id -eq 'data') { $dataSize = $size; break }
  $pos += 8 + $size + ($size -band 1)
}
if ($dataSize -le 0) { throw "could not locate data chunk in $OutFile" }
$duration = $dataSize / 32000.0
Write-Host ("ab_long.wav: rate={0}, {1:F2}s, {2} bytes -> {3}" -f $Rate, $duration, $bytes.Length, $OutFile)
if ($duration -lt 120.0) {
  throw ("ab_long.wav is {0:F2}s, requires >= 120s. Lower -Rate or lengthen the reference." -f $duration)
}
