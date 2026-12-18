param([Parameter(Mandatory=$true)][string]$GameRoot, [Parameter(Mandatory=$true)][string]$Inputs)
# Headless Duels suite: compiles core + engine + content sources with the tests and runs them inside the game's own
# Mono against the real SabberStone engine (cwd = game root). Build outputs go to %TEMP% (never an .exe under the
# game folder: SoloStone's firewall check refuses unknown executables). Writes data\duels-content-status.tsv.
$ErrorActionPreference = 'Stop'
$tests = $PSScriptRoot; $mod = Split-Path $tests
$game = if ($GameRoot) { (Resolve-Path $GameRoot).Path } else { (Resolve-Path (Join-Path $mod '..\..')).Path }
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Inputs = (Resolve-Path -LiteralPath $Inputs).Path
$bin = Join-Path $env:TEMP ('SoloStone.Duels.tests-' + [Guid]::NewGuid().ToString('N'))
if ($bin.StartsWith($game.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Choose TEMP outside the game directory' }
New-Item -ItemType Directory -Force $bin, "$bin\docs" | Out-Null
Copy-Item -LiteralPath "$mod\data" -Destination $bin -Recurse
foreach ($file in @('duels-catalog.json','expansion-texts.tsv','duels-treasures-master.json','custom-treasure-art.tsv','duels-content-status.tsv')) {
    Copy-Item -LiteralPath (Join-Path $Inputs $file) -Destination "$bin\data"
}
$bindings = & "$mod\New-LocalBindings.ps1" -Inputs $Inputs -OutputDirectory $bin
& $csc /nologo /out:"$bin\RunMono.exe" "$tests\RunMono.cs"; if ($LASTEXITCODE) { throw 'RunMono build failed' }
$refs = @("$game\BepInEx\plugins\SabberStoneCore.dll", "$game\BepInEx\unstripped_corlib\netstandard.dll",
          "$game\BepInEx\plugins\SoloStone.Plugin.dll", "$game\BepInEx\core\0Harmony.dll") | ForEach-Object { "/r:$_" }
$sources = @(Get-ChildItem "$mod\src\Core\*.cs", "$mod\src\Core\Buckets\*.cs", "$mod\src\Core\Opponents\*.cs", "$mod\src\Engine\*.cs", "$mod\src\Engine\Ai\*.cs", "$mod\src\Content\*.cs" | ForEach-Object FullName) + "$tests\DuelsTests.cs" + "$tests\HeroTests.cs" + "$tests\UpgradeTests.cs" + "$tests\MozakiTests.cs" + "$tests\IlluciaTests.cs" + "$tests\OmuTests.cs" + "$tests\V011Tests.cs" + "$tests\LilianTests.cs" + "$tests\V012Tests.cs" + "$tests\SlateTests.cs" + "$tests\WillowTests.cs" + "$tests\FireheartTests.cs" + "$tests\HeroSelectTests.cs" + "$tests\SaiTests.cs" + "$tests\V017Tests.cs" + "$tests\RattlegoreTests.cs" + "$tests\V019Tests.cs" + "$tests\TreasureTests.cs" + "$tests\TreasureTests3.cs" + "$tests\TreasureTests4.cs" + "$tests\BucketTests.cs" + "$tests\BucketQualityTests.cs" + "$tests\AutoWinTests.cs" + "$tests\SynergyBucketTests.cs" + "$tests\OpponentTests.cs" + "$tests\OpponentAiTests.cs" + "$tests\BucketVarietyTests.cs" + "$tests\TreasureAuditTests.cs" + "$tests\TreasureOverhaulTests.cs" + "$tests\ActiveTreasureTests.cs" + "$tests\RewardTests.cs" + "$tests\VictoryTests.cs" + "$tests\EmptyBucketTests.cs" + "$tests\LadderBucketTests.cs" + "$tests\V030Tests.cs" + "$tests\DeckConditionTests.cs" + "$tests\RewardOrderTests.cs" + "$tests\HealthCapTests.cs" + "$tests\RenoTests.cs"
& $csc /nologo /codepage:65001 /nowarn:1701,1702 /out:"$bin\DuelsTests.exe" @refs @sources $bindings; if ($LASTEXITCODE) { throw 'test build failed' }
Push-Location $game
try {
    & "$bin\RunMono.exe" "$bin\DuelsTests.exe" "$bin\data\duels-catalog.json" "$bin\data\duels-content-status.tsv" "$bin\work"
    $code = $LASTEXITCODE
} finally { Pop-Location }
exit $code
