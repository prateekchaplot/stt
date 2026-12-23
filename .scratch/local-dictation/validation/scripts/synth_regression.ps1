# Regenerate the TTS regression corpus (audio local-only) and the checked-in
# Written Form references, using the original stt-measure spoken texts/rates.
#
# Audio:       validation/audio/regression/<name>.wav  (local-only, not committed)
# References:  validation/references/regression/<name>.txt (checked in, Written Form)
# Variants:    prose_30_silence.wav, jargon_60_silence.wav (+3.0 s trailing silence)
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File scripts/synth_regression.ps1
#   powershell -ExecutionPolicy Bypass -File scripts/synth_regression.ps1 -OutDir C:\some\dir -RefsDir C:\some\refs
param(
  [string]$OutDir,
  [string]$RefsDir
)
$ErrorActionPreference = 'Stop'
$validationRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutDir)  { $OutDir  = Join-Path $validationRoot 'audio\regression' }
if (-not $RefsDir) { $RefsDir = Join-Path $validationRoot 'references\regression' }
New-Item -ItemType Directory -Force -Path $OutDir, $RefsDir | Out-Null

# Spoken text used to synthesize audio (unchanged from ticket 10's synth.ps1).
# numbers_30 is spoken in spoken form, but its reference is Written Form (spec 6/9.2).
$spoken = @{
  cmd_short = @'
Open the project dashboard and show me the build status for last night's pipeline.
'@

  numbers_30 = @'
Let me confirm the details. The invoice number is 4472913, dated March third, twenty twenty-five. The total amount due is twelve thousand four hundred fifty-six dollars and seventy-five cents. Please schedule the follow-up call for Tuesday, November eighteenth, at two fifteen in the afternoon, Eastern time. The reference code is A one two dash B three four, and the account balance as of December thirty-first was three thousand eighty-two euros.
'@

  jargon_60 = @'
For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to gRPC with protocol buffers version three. The Kubernetes cluster runs on node pools tagged worker-pool-alpha, and the ingress controller is configured with TLS termination using Let's Encrypt certificates. Please update the environment variable DATABASE_URL to point at the read replica, bump the container image to version 2.14.7-rc1, and rerun the integration test suite, especially the tests covering OAuth2 token refresh and the WebSocket streaming layer. Also file a ticket about the memory leak in the Redis cache eviction policy.
'@

  prose_30 = @'
The quick brown fox jumps over the lazy dog while the rest of the world keeps turning. Good writing is about clarity first and style second, and a good transcript should capture every word that was actually spoken, in the order it was spoken, without adding or dropping anything.
'@

  prose_60 = @'
The history of computing is full of machines that were ahead of their time. From mainframes filling entire rooms to the pocket devices we carry today, the trend has always been toward smaller, faster, and more accessible tools. What changed most recently is that these tools became intelligent enough to understand us, not just the commands we type. Speech recognition crossed a threshold a few years ago where the errors became rare enough that people started trusting it with real work, drafting documents, writing code, taking notes in meetings. That shift from novelty to utility happened faster than almost anyone predicted, and it is still accelerating.
'@

  prose_120 = @'
Consider the morning routine of a knowledge worker in the modern era. The alarm goes off, and before the feet touch the floor, the assistant has already summarized overnight messages and flagged the two items that actually need a decision today. Coffee brews while the commute scrolls through a briefing that reads like it was written by a very well-read colleague. At the desk, the first hour is protected for deep work, no meetings, no notifications, just the hardest problem on the list. This ritual, once a luxury of authors and researchers, is now a standard recommendation in productivity books, because the evidence is clear that context switching costs more than most people realize. The tools that enable it keep getting quieter and more capable. Transcription, once a separate chore performed by a dedicated assistant, is now a ambient feature that simply happens while you talk. You dictate a thought into the air, and thirty seconds later it is a paragraph in your document, punctuated correctly, with the technical terms spelled the way you would have spelled them. The friction between thinking and writing keeps dissolving, and what remains is the thinking itself. That is the promise, and the measure of any tool in this space is how honestly it keeps that promise on an ordinary Tuesday, with an ordinary voice, in an ordinary room.
'@
}

# Reference text written to refs/. Written Form for numbers_30; identical to
# the spoken text for the other clips (already Written Form).
$references = @{}
foreach ($k in $spoken.Keys) { $references[$k] = $spoken[$k].Trim() }
$references["numbers_30"] = @'
Let me confirm the details. The invoice number is 447-2913, dated March 3, 2025. The total amount due is $12,456.75. Please schedule the follow-up call for Tuesday, November 18, at 2:15 in the afternoon, Eastern Time. The reference code is A12-B34, and the account balance as of December 31 was __EURO__3,082.
'@.Trim().Replace('__EURO__', [string][char]0x20AC)

$dll = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech' -Recurse -Filter *.dll |
  Select-Object -First 1 -ExpandProperty FullName
if (-not $dll) { throw 'System.Speech assembly not found' }
[void][Reflection.Assembly]::LoadFrom($dll)

$asm = [Reflection.Assembly]::LoadFrom($dll)
$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(
  16000,
  [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,
  [System.Speech.AudioFormat.AudioChannel]::Mono)
$rates = @{ cmd_short = 0; numbers_30 = 0; prose_30 = -4; prose_60 = -3; jargon_60 = -3; prose_120 = -3 }
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

foreach ($name in ($spoken.Keys | Sort-Object)) {
  $path = Join-Path $OutDir "$name.wav"
  $synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
  $synth.Rate = $rates[$name]
  $synth.SetOutputToWaveFile($path, $fmt)
  $synth.Speak($spoken[$name].Trim())
  $synth.Dispose()
  [IO.File]::WriteAllText((Join-Path $RefsDir "$name.txt"), $references[$name], $utf8NoBom)
  Write-Host ("{0}: {1} bytes -> {2}" -f $name, (Get-Item $path).Length, $path)
}

# Trailing-silence variants (+3.0 s), matching the existing regression corpus.
$variants = Join-Path $PSScriptRoot 'make_variants.py'
python $variants --audio-dir $OutDir --silence-seconds 3.0
if ($LASTEXITCODE -ne 0) { throw "make_variants.py failed ($LASTEXITCODE)" }
Write-Host "Regression TTS corpus regenerated under $OutDir and $RefsDir"
