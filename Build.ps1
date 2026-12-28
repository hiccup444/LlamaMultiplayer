param(
    [string]$Game = "C:\Program Files (x86)\Steam\steamapps\common\Wish Upon A Llama",
    [string]$SdkVersion
)
$ErrorActionPreference = 'Stop'

$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
if (!$SdkVersion) { $SdkVersion = & $dotnet --version }
$compiler = Join-Path (Split-Path -Parent $dotnet) "sdk\$SdkVersion\Roslyn\bincore\csc.dll"
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "Can't find the compiler for .NET SDK $SdkVersion." }

$managed = Join-Path $Game 'Wish Upon A Llama_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
$references = @(
    "$managed\Unity*.dll", "$managed\AstarPathfindingProject.dll", "$managed\Assembly-CSharp.dll"
    "$managed\mscorlib.dll", "$managed\System*.dll", "$managed\netstandard.dll"
    "$managed\UniTask.dll", "$managed\Newtonsoft.Json.dll", "$managed\com.rlabrecque.steamworks.net.dll"
    "$core\BepInEx.dll", "$core\0Harmony.dll"
)

$name = 'LlamaMultiplayer'
$output = $PSScriptRoot
$source = "$PSScriptRoot\Source"

# The list is too long for a Windows command line.
$files = @(
    foreach ($dll in Get-ChildItem -Path $references -File) { '/r:"{0}"' -f $dll.FullName }
    foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse -Filter *.cs) { '"{0}"' -f $file.FullName }
    foreach ($lang in Get-ChildItem -LiteralPath "$PSScriptRoot\Languages" -File -Filter *.txt) {
        '/resource:"{0}",Languages.{1}' -f $lang.FullName, $lang.BaseName
    }
)

$list = [IO.Path]::GetTempFileName()
try {
    Set-Content -LiteralPath $list -Value $files -Encoding UTF8
    & $dotnet $compiler /nologo /nostdlib /nowarn:0618 /target:library /optimize+ /deterministic+ "/out:$output\$name.dll" "@$list"
    if ($LASTEXITCODE) { throw "Couldn't build $name with SDK $SdkVersion." }
}
finally {
    Remove-Item -LiteralPath $list
}
