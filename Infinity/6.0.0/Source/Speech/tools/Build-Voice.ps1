$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$speech=(Get-ChildItem -LiteralPath "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech" -Recurse -Filter 'System.Speech.dll' | Select-Object -First 1).FullName
$output=Join-Path $root 'work\LocalVoice.exe'
$compiler=Join-Path (Split-Path -Parent (Get-Command dotnet).Source) "sdk\$(dotnet --version)\Roslyn\bincore\csc.dll"
& dotnet $compiler /nologo /deterministic /optimize+ /target:exe /nostdlib+ /noconfig "/r:$framework\mscorlib.dll" "/r:$framework\System.dll" "/r:$framework\System.Xml.dll" "/r:$speech" "/out:$output" "$root\src\Speech\LocalVoice.cs"
if ($LASTEXITCODE) { throw "Could not build offline speech worker." }
$hash=(Get-FileHash -LiteralPath $output).Hash.ToLowerInvariant()
"namespace InfinityToolkit { internal static class Worker { internal const string Expected = ""$hash""; } }" | Set-Content -LiteralPath "$root\src\Shared\Worker.cs" -Encoding ASCII
& $output --voices
