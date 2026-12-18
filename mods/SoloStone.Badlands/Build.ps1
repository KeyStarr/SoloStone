param(
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [Parameter(Mandatory=$true)][string]$Inputs,
    [string]$PluginDir = (Join-Path $GameRoot 'BepInEx\plugins')
)
$ErrorActionPreference = 'Stop'
$name = Split-Path $PSScriptRoot -Leaf
$index = Join-Path $Inputs 'client-cards.tsv'
$bindings = @{}
foreach ($row in Get-Content -LiteralPath (Join-Path $Inputs 'effects.tsv') -Encoding UTF8) {
    $key, $value = $row.Split([char]9)
    if ($key -cnotmatch '^[A-Za-z][A-Za-z0-9_]*$' -or $value -cnotmatch '^[A-Za-z0-9_]+:[0-9a-f]{32}$' -or $bindings.ContainsKey($key)) {
        throw "Invalid or duplicate effect binding for $key"
    }
    $bindings[$key] = $value
}
$constants = foreach ($key in ($bindings.Keys | Sort-Object)) {
    'internal const string ' + $key + ' = "' + $bindings[$key] + '";'
}
$generated = Join-Path $Inputs 'LocalEffects.g.cs'
if (Test-Path $generated) { throw 'Choose a clean input directory without LocalEffects.g.cs' }
@("namespace $name { internal static class LocalEffects {", $constants, '}}') | ForEach-Object { $_ } | Set-Content -LiteralPath $generated -Encoding UTF8
$refs = @(
    "$GameRoot\BepInEx\core\BepInEx.dll"
    "$GameRoot\BepInEx\core\0Harmony.dll"
    "$PluginDir\SabberStoneCore.dll"
    "$PluginDir\SoloStone.Plugin.dll"
    "$GameRoot\BepInEx\unstripped_corlib\netstandard.dll"
    "$GameRoot\Hearthstone_Data\Managed\UnityEngine.dll"
    "$GameRoot\Hearthstone_Data\Managed\UnityEngine.CoreModule.dll"
    "$GameRoot\Hearthstone_Data\Managed\blizzard.bgsclient.dll"
) | ForEach-Object { "/r:$_" }
$sources = (Get-ChildItem "$PSScriptRoot\src" -Recurse -Filter '*.cs' -File).FullName
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:library /langversion:5 /codepage:65001 /optimize+ /nowarn:1684,1701,1702 "/out:$Inputs\$name.dll" "/resource:$index,$name.client-cards.tsv" @refs @sources $generated
if ($LASTEXITCODE) { throw "Compilation failed for $name" }
