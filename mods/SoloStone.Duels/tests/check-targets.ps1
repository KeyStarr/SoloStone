param([Parameter(Mandatory=$true)][string]$GameRoot, [Parameter(Mandatory=$true)][string]$PluginDll)
$ErrorActionPreference='Stop'
Add-Type -Path "$GameRoot\BepInEx\core\Mono.Cecil.dll"
function Read-DuelsModule($file) {
    [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path $file).Path)
}
$client=Read-DuelsModule "$GameRoot\Hearthstone_Data\Managed\Assembly-CSharp.dll"
$solo=Read-DuelsModule "$GameRoot\BepInEx\plugins\SoloStone.Plugin.dll"
$engine=Read-DuelsModule "$GameRoot\BepInEx\plugins\SabberStoneCore.dll"
$types=@{}
foreach($module in $client,$solo,$engine) {
    foreach($t in $module.Types) { $types[$t.FullName]=$t }
}
$checks=@{}
function Test-DuelsTarget($type,$name,$count=-1) {
    $key="$type.$name/$count"
    $t=$types[$type]
    while($null -ne $t){
        $matchesMethod=@($t.Methods | Where-Object {$_.Name -ceq $name -and ($count -lt 0 -or $_.Parameters.Count -eq $count)})
        if($matchesMethod.Count){ $checks[$key]=$true; return }
        if(!$t.BaseType){break}
        $t=$types[$t.BaseType.FullName]
    }
    $checks[$key]=$false
}
$source=(Get-ChildItem "$PSScriptRoot\..\src\Plugin\*.cs" | ForEach-Object {Get-Content $_.FullName -Raw}) -join "`n"
$aliases=@{probe='NativeUIProbe';gsdm='GameSaveDataManager';home='NativeHomeUI';profile='LocalProfile';ladder='LocalLadder'}
foreach($hit in [regex]::Matches($source,'(?:(?:Try|Patch|Post)\(harmony, |DuelsPlugin.Method\()(?:(?:typeof\((\w+)\))|(probe|gsdm|home|profile|ladder)), "(\w+)"')){
    $type=$hit.Groups[1].Value
    if(!$type){$type=$aliases[$hit.Groups[2].Value]}
    Test-DuelsTarget $type $hit.Groups[3].Value
}
Test-DuelsTarget LocalLadder StartSelected 8
Test-DuelsTarget LocalProfile BeginLaunch 8
Test-DuelsTarget NativeUIProbe SaveLocalDraft 2
Test-DuelsTarget CollectionDeck AddCard 6
Test-DuelsTarget CollectionDeck RemoveCard 6
Test-DuelsTarget CardWithPremiumStatus .ctor 3
Test-DuelsTarget CardDef GetPortraitTexture 4
Test-DuelsTarget CollectionDeckTray EnterEditDeckModeForTavernBrawl 2
Test-DuelsTarget CollectionDeckTray EnterDeckEditForPVPDR 1
Test-DuelsTarget CollectionManager SetEditedDeck 2
Test-DuelsTarget SabberStoneCore.Model.Game .ctor 6
Test-DuelsTarget SabberStoneCore.Model.Entities.Entity FromCard 8
Test-DuelsTarget NativeMatch SendOption 5
foreach ($method in 'GetDeckSize','GetMinimumAllowedDeckSize','GetDeckSizeWhileEditing') {
    Test-DuelsTarget DeckRuleset $method
}
foreach ($method in 'GetMaximumDeckSize','GetMinimumDeckSize') {
    Test-DuelsTarget DeckRule_DeckSize $method 1
}
foreach ($method in 'GenerateResults','GenerateUnOrderedResults') {
    Test-DuelsTarget CollectibleCardFilter $method 0
}
Test-DuelsTarget NativeUIProbe EnsurePreference
Test-DuelsTarget GameSaveDataManager SaveSubkeyToLocalCache
Test-DuelsTarget ClientBridge StartLocalMatch 5
Test-DuelsTarget LocalLadder Observe 2
Test-DuelsTarget LocalProfile Settle 10
Test-DuelsTarget CollectionManager FindCards
function Test-DuelsParameters($type,$method,[string[]]$expected) {
    $key="$type.$method($($expected -join ', '))"
    $checks[$key]=$false
    foreach($m in $types[$type].Methods) {
        if ($m.Name -cne $method -or $m.Parameters.Count -ne $expected.Count) { continue }
        if (($m.Parameters.ParameterType.Name -join ',') -ceq ($expected -join ',')) {
            $checks[$key]=$true
            return
        }
    }
}
Test-DuelsParameters SabberStoneCore.Model.Snapshots.SnapshotCodec Save @('Game','Boolean')
Test-DuelsParameters LocalProfile ProgressionGrantedCount @('LocalProfileData','String','Int32')
Test-DuelsParameters CollectionDeck AddCard @('String','TAG_PREMIUM','Int32','Boolean','EntityDef','RuleType[]')
Test-DuelsParameters CardDef GetPortraitTexture @('TAG_PREMIUM','Int32','Boolean','Boolean')
Test-DuelsParameters LocalLadder StartSelected @('String','LocalDeck','Boolean','Boolean','Boolean','Boolean','Boolean','Boolean')
Test-DuelsParameters LocalProfile BeginLaunch @('String','String','Int32','NpcEncounter','LocalAchievementPendingContext','String','Action`1','LocalPlacementOpponent')
foreach($pair in 'LocalProfile.armedDebugScenario','NativeUIProjection.PlayerLoanerKeys','ClientBridge.match','NativeMatch.premiumDeckCards','CollectionManager.m_decks','CollectionManager.m_baseDecks') {
    $type,$field=$pair.Split('.')
    $checks[$pair]=$types[$type].Fields.Name -ccontains $field
}
$missing=@($checks.Keys | Where-Object {!$checks[$_]})
"Checked $($checks.Count) client and engine bindings"
if($missing.Count){throw "Missing targets: $missing"}

# Compare the compiled Harmony patch argument types with the installed game without executing client code.
$mod=Read-DuelsModule $PluginDll
$aliases.adapter='Hearthstone.DungeonCrawl.DungeonCrawlDataAdventureAdapter'
$bindings=0
foreach($line in ($source -split "`n")){
    if($line -notmatch '(?:Try|Patch|Post)\(harmony, (?:typeof\((\w+)\)|(gsdm|probe|adapter)), "(\w+)", .*?"(\w+)"'){continue}
    $type=$Matches[1]; if(!$type){$type=$aliases[$Matches[2]]}
    $name=$Matches[3]; $hook=$Matches[4]
    $methods=@($types[$type].Methods | Where-Object Name -ceq $name)
    $patchType=if ($line.Contains('Try(harmony,')) {'NativeDuelsUI'} else {'NativeDuelsDeck'}
    $patch=@($mod.GetType("SoloStoneMods.Duels.Plugin.$patchType").Methods | Where-Object Name -ceq $hook)
    if ($patch.Count -ne 1 -or !$methods.Count) { throw "Cannot bind $hook to $type.$name" }
    $valid=$false
    foreach($original in $methods){
        $ok=$true
        foreach($arg in $patch[0].Parameters){
            if($arg.Name -eq '__result'){ $expected=$original.ReturnType }
            elseif($arg.Name -eq '__instance'){ $expected=$original.DeclaringType }
            elseif($arg.Name -match '^__(\d+)$'){
                if([int]$Matches[1] -ge $original.Parameters.Count){$ok=$false;break}
                $expected=$original.Parameters[[int]$Matches[1]].ParameterType
            }else{continue}
            $actual=$arg.ParameterType.FullName.TrimEnd('&')
            if($actual -ne 'System.Object' -and $actual -cne $expected.FullName.TrimEnd('&')){$ok=$false;break}
        }
        if($ok){$valid=$true;break}
    }
    if(!$valid){throw "Incompatible Harmony arguments in $hook on $type.$name ($actual vs $expected)"}
    $bindings++
}
"Checked $bindings native patch signatures"

