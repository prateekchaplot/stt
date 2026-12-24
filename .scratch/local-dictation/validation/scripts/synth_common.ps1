# Shared helper for synth scripts: locate and load Windows SpeechSynthesis.
function Import-SystemSpeechAssembly {
  $dll = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech' -Recurse -Filter *.dll |
    Select-Object -First 1 -ExpandProperty FullName
  if (-not $dll) { throw 'System.Speech assembly not found' }
  [void][Reflection.Assembly]::LoadFrom($dll)
}
