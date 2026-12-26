param(
    [Parameter(Mandatory=$true)][string]$GameRoot,
    [Parameter(Mandatory=$true)][string]$Inputs
)
# Builds SoloStone.Duels.dll (C# 5, .NET Framework csc like the other SoloStone mods).
# Builds a local DLL from user-supplied client inputs outside the source tree.
$ErrorActionPreference = 'Stop'
$mod = $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$managed = "$game\Hearthstone_Data\Managed"
$bepInEx = "$game\BepInEx"
$Inputs = (Resolve-Path -LiteralPath $Inputs).Path
$out = Join-Path $Inputs 'SoloStone.Duels.dll'
$bindings = & "$mod\New-LocalBindings.ps1" -Inputs $Inputs -OutputDirectory $Inputs
$references = @(
    "$bepInEx\core\BepInEx.dll"
    "$bepInEx\core\0Harmony.dll"
    "$bepInEx\plugins\SabberStoneCore.dll"
    "$bepInEx\plugins\SoloStone.Plugin.dll"   # 0.25: SoloStone NPC brain types (GoldenPilot, NpcWorldHooks, skill tiers)
    "$bepInEx\unstripped_corlib\netstandard.dll"
    "$managed\Assembly-CSharp.dll"
    "$managed\Blizzard.T5.ServiceLocator.dll"
    "$managed\UnityEngine.dll"
    "$managed\UnityEngine.CoreModule.dll"
    "$managed\UnityEngine.AnimationModule.dll"
    "$managed\PlayMaker.dll"
    "$managed\UnityEngine.IMGUIModule.dll"
    "$managed\UnityEngine.InputLegacyModule.dll"
    "$managed\UnityEngine.TextRenderingModule.dll"
    "$managed\UnityEngine.ScreenCaptureModule.dll"
    "$managed\UnityEngine.PhysicsModule.dll"
    "$managed\Blizzard.T5.AssetManager.dll"
    "$managed\Blizzard.T5.AssetLoader.dll"
    "$managed\Blizzard.T5.UberText.Runtime.dll"
    "$managed\blizzard.bgsclient.dll"
    "$managed\Blizzard.T5.Game.dll"
    "$managed\Blizzard.T5.UI.Core.dll"
    "$managed\Blizzard.T5.UberText.Runtime.dll"
) | ForEach-Object { "/r:$_" }
$sources = Get-ChildItem -LiteralPath "$mod\src" -Recurse -Filter '*.cs' | Select-Object -ExpandProperty FullName
# Guard: every Harmony patch named in Try(...)/Patch(...)/Post(...) must exist as a method, or the original screens switch
# themselves off at startup (a deleted patch method once did exactly that).
$all = ($sources | ForEach-Object { Get-Content -LiteralPath $_ -Raw }) -join "`n"
$named = [regex]::Matches($all, '(?:Try|Patch|Post)\(harmony, [^,]+, "[A-Za-z]+", (?:null|[^,]+?), "([A-Za-z]+)"|(?:Patch|Post)\(harmony, [^,]+, "[A-Za-z]+", "([A-Za-z]+)"') |
    ForEach-Object { if ($_.Groups[1].Success) { $_.Groups[1].Value } else { $_.Groups[2].Value } } | Sort-Object -Unique
$lost = $named | Where-Object { $all -notmatch ("static [A-Za-z<>]+ " + $_ + "\(") }
if ($lost) { throw "Harmony patch methods missing: $($lost -join ', ')" }
Write-Host "Patch methods present: $($named.Count)"
$resources = @(
    "/resource:$Inputs\duels-catalog.json,duels-catalog.json"
    "/resource:$Inputs\duels-content-status.tsv,duels-content-status.tsv"
    "/resource:$mod\data\duels-denylist.tsv,duels-denylist.tsv"
    "/resource:$Inputs\expansion-texts.tsv,expansion-texts.tsv"
    "/resource:$Inputs\duels-treasures-master.json,duels-treasures-master.json"
    "/resource:$mod\data\buckets\archetypes.json,buckets/archetypes.json"
    "/resource:$mod\data\buckets\templates.json,buckets/templates.json"
    "/resource:$mod\data\buckets\mechanic-graph.json,buckets/mechanic-graph.json"
    "/resource:$mod\data\buckets\mechanic-overrides.tsv,buckets/mechanic-overrides.tsv"
    "/resource:$mod\data\opponents\profiles-22.json,opponents/profiles-22.json"
    "/resource:$mod\data\opponents\profiles-reno.json,opponents/profiles-reno.json"
    "/resource:$mod\data\buckets\config.json,buckets/config.json"
    "/resource:$mod\data\buckets\card-overrides.tsv,buckets/card-overrides.tsv"
    "/resource:$mod\data\buckets\custom-expansions.json,buckets/custom-expansions.json"
    "/resource:$mod\data\treasure-eligibility.json,treasure-eligibility.json"
    "/resource:$mod\data\custom-treasures.json,custom-treasures.json"
    "/resource:$Inputs\custom-treasure-art.tsv,custom-treasure-art.tsv"
    "/resource:$mod\data\custom-active-treasures.json,custom-active-treasures.json"
    "/resource:$mod\data\buckets\synergy-links.tsv,buckets/synergy-links.tsv"
    "/resource:$mod\data\buckets\anti-synergies.tsv,buckets/anti-synergies.tsv"
    "/resource:$mod\data\opponents\config.json,opponents/config.json"
    "/resource:$mod\data\opponents\archetypes.tsv,opponents/archetypes.tsv"
    "/resource:$mod\data\opponents\names.txt,opponents/names.txt"
)
& $csc /nologo /utf8output /codepage:65001 /nowarn:1684,0414,0169 /optimize+ /target:library "/out:$out" @references @resources @sources $bindings
if ($LASTEXITCODE -ne 0) { throw "SoloStone.Duels compilation failed ($LASTEXITCODE)." }
Write-Host "Built $out"
