# End-to-end Windows smoke test for SoloStone's real Inno Setup installer,
# in-place upgrade, signed offline .ssupdate update, return-to-stable with
# save-schema protection, and unins000.exe uninstall.
#
# Uses zero Blizzard files: compiles tiny synthetic net48 stubs for
# Assembly-CSharp.dll and Hearthstone.exe, throwaway minisign keys from
# SoloStone.Launcher.Tests, and a minimal synthetic payload.
param(
    [string]$Dotnet = 'dotnet',
    [string]$Python = 'python',
    [string]$ScreenshotDir = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path $PSScriptRoot -Parent
$work = Join-Path ([System.IO.Path]::GetTempPath()) ("solostone-smoke-" + [Guid]::NewGuid().ToString('N'))
$root = Join-Path $env:LOCALAPPDATA 'SoloStone'
$utf8NoBom = [System.Text.UTF8Encoding]::new($false)

function Write-Text([string]$Path, [string]$Content) {
    $parent = Split-Path -Parent $Path
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    [System.IO.File]::WriteAllText($Path, $Content, $utf8NoBom)
}

function Write-AsciiBytes([string]$Path, [string]$Content) {
    $parent = Split-Path -Parent $Path
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    [System.IO.File]::WriteAllBytes($Path, [System.Text.Encoding]::ASCII.GetBytes($Content))
}

function Get-Sha256Upper([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "ASSERTION FAILED: $Message" }
}

function Invoke-Checked([string]$Exe, [string[]]$Arguments, [string]$Label) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE"
    }
}

function Wait-Until([scriptblock]$Predicate, [int]$TimeoutSeconds, [string]$Description) {
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        if (& $Predicate) { return }
        Start-Sleep -Milliseconds 500
    }
    throw "Timed out after ${TimeoutSeconds}s waiting for: $Description"
}

function Stop-StrayLaunchers([string]$InstallRoot) {
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while ([DateTime]::UtcNow -lt $deadline) {
        $helpers = @(Get-CimInstance Win32_Process -Filter "Name='SoloStone.exe'" -ErrorAction SilentlyContinue |
            Where-Object { $_.CommandLine -and ($_.CommandLine -match 'finish-(swap|undo|return-stable)') })
        if ($helpers.Count -eq 0) { break }
        Start-Sleep -Milliseconds 500
    }
    $rootPrefix = $InstallRoot.TrimEnd('\') + '\'
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='SoloStone.exe'" -ErrorAction SilentlyContinue)
    foreach ($proc in $procs) {
        if ($proc.ExecutablePath -and $proc.ExecutablePath.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            Write-Host "Stopping spawned launcher PID $($proc.ProcessId) ($($proc.CommandLine))"
            Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
        }
    }
    Start-Sleep -Milliseconds 500
}

function New-Bundle([string]$LauncherOut, [string]$DestDir, [string]$Version, [int]$SaveSchema, [string]$MarkerText) {
    if (Test-Path -LiteralPath $DestDir) { Remove-Item -LiteralPath $DestDir -Recurse -Force }
    New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
    foreach ($file in Get-ChildItem -LiteralPath $LauncherOut -File | Where-Object { $_.Extension -ne '.pdb' }) {
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $DestDir $file.Name)
    }
    $release = [ordered]@{
        schema = 1
        version = $Version
        saveSchema = $SaveSchema
        sourceRevision = "smoke-$Version"
    }
    Write-Text (Join-Path $DestDir 'release.json') ($release | ConvertTo-Json -Depth 4)
    Copy-Item -LiteralPath (Join-Path $repoRoot 'installer\NOTICE.txt') -Destination (Join-Path $DestDir 'NOTICE.txt')

    $payload = Join-Path $DestDir 'payload'
    New-Item -ItemType Directory -Path $payload -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot 'client.config') -Destination (Join-Path $payload 'client.config')
    $doorstop = @"
[General]
enabled=true
target_assembly=BepInEx\core\BepInEx.Preloader.dll
redirect_output_log=false
ignore_disable_switch=false

[UnityMono]
dll_search_path_override=BepInEx\unstripped_corlib
"@
    Write-AsciiBytes (Join-Path $payload 'doorstop_config.ini') $doorstop
    Write-AsciiBytes (Join-Path $payload 'winhttp.dll') 'synthetic-winhttp-stub'
    Write-AsciiBytes (Join-Path $payload 'BepInEx\core\BepInEx.dll') 'synthetic-bepinex-stub'
    Write-AsciiBytes (Join-Path $payload 'BepInEx\core\BepInEx.Preloader.dll') 'synthetic-preloader-stub'
    Write-AsciiBytes (Join-Path $payload 'BepInEx\core\0Harmony.dll') 'synthetic-harmony-stub'
    Write-AsciiBytes (Join-Path $payload 'BepInEx\unstripped_corlib\mscorlib.dll') 'synthetic-corlib-stub'
    Write-AsciiBytes (Join-Path $payload 'BepInEx\plugins\SoloStone.Plugin.dll') "synthetic-plugin-$MarkerText"
    Write-AsciiBytes (Join-Path $payload 'BepInEx\plugins\SabberStoneCore.dll') "synthetic-engine-$MarkerText"

    $pins = [ordered]@{}
    foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse | Sort-Object FullName) {
        $rel = $file.FullName.Substring($payload.Length + 1).Replace('\', '/')
        $pins[$rel] = Get-Sha256Upper $file.FullName
    }
    $payloadManifest = [ordered]@{
        schema = 1
        bepInExVersion = '5.4.23.0'
        doorstopVersion = '4.4.0'
        sourceRevision = "smoke-$Version"
        engineSha256 = $pins['BepInEx/plugins/SabberStoneCore.dll']
        pluginSha256 = $pins['BepInEx/plugins/SoloStone.Plugin.dll']
        files = $pins
    }
    Write-Text (Join-Path $DestDir 'payload.json') ($payloadManifest | ConvertTo-Json -Depth 5)
}

function New-ForwardSlashZip([string]$SourceDir, [string]$ZipPath) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    $parent = Split-Path -Parent $ZipPath
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    $archive = [System.IO.Compression.ZipFile]::Open($ZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $SourceDir -File -Recurse | Sort-Object FullName) {
            if ($file.Name -like 'unins*' -or $file.Name -eq '.solostone-app') { continue }
            $rel = $file.FullName.Substring($SourceDir.Length + 1).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $file.FullName, $rel, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {
        $archive.Dispose()
    }
}

function Read-Json([string]$Path) {
    Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

function Read-SharedText([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return '' }
    $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete)
    try {
        $sr = [System.IO.StreamReader]::new($fs, $utf8NoBom, $true)
        try { return $sr.ReadToEnd() } finally { $sr.Dispose() }
    } finally { $fs.Dispose() }
}

function Invoke-ProcessWait([string]$Exe, [string]$Arguments, [int]$TimeoutSeconds = 120) {
    # Redirect to files (not pipes): handed-off helpers (finish-swap / finish-return-stable)
    # and the follow-up launcher inherit std handles when spawned with UseShellExecute=false,
    # which would hang ReadToEndAsync().Result forever after the parent process exits.
    $id = [Guid]::NewGuid().ToString('N')
    $outFile = Join-Path $work "proc-$id.out"
    $errFile = Join-Path $work "proc-$id.err"
    $proc = Start-Process -FilePath $Exe -ArgumentList $Arguments -NoNewWindow -PassThru `
        -RedirectStandardOutput $outFile -RedirectStandardError $errFile
    if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
        try { $proc.Kill() } catch {}
        throw "Timed out running: $Exe $Arguments"
    }
    $proc.WaitForExit()
    return [pscustomobject]@{
        ExitCode = $proc.ExitCode
        StdOut = Read-SharedText $outFile
        StdErr = Read-SharedText $errFile
    }
}

function Invoke-InnoWait([string]$Exe, [string[]]$Arguments, [string]$Label, [int]$TimeoutSeconds = 180) {
    $proc = Start-Process -FilePath $Exe -ArgumentList $Arguments -PassThru
    if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
        try { $proc.Kill() } catch {}
        throw "$Label timed out after ${TimeoutSeconds}s"
    }
    $proc.WaitForExit()
    return $proc.ExitCode
}

$originalFirewallProfiles = @{}
if (Test-Path -LiteralPath $root) {
    throw "Refusing to overwrite existing $root"
}

try {
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    $outDir = Join-Path $work 'out'
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null

    Write-Host '=== [1/8] Building synthetic client (zero Blizzard files) ==='
    $stubSrc = Join-Path $work 'stub-src'
    $clientDir = Join-Path $work 'synthetic-client'
    $managedDir = Join-Path $clientDir 'Hearthstone_Data\Managed'
    New-Item -ItemType Directory -Path $stubSrc, $managedDir -Force | Out-Null

    $asmProj = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <AssemblyName>Assembly-CSharp</AssemblyName>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
'@
    $asmCs = @'
public class Network
{
    public const string CosmeticVersion = "37.0";
    public static string BranchName => "37.0.0";
}

public class TelemetryManager
{
    public static string ProgramVersion => "37.0.0.123456";
}
'@
    Write-Text (Join-Path $stubSrc 'asm\Assembly-CSharp.csproj') $asmProj
    Write-Text (Join-Path $stubSrc 'asm\Stubs.cs') $asmCs
    $asmOut = Join-Path $work 'asm-out'
    Invoke-Checked $Dotnet @('build', (Join-Path $stubSrc 'asm\Assembly-CSharp.csproj'), '-c', 'Release', '-p:NuGetAudit=false', '--output', $asmOut) 'Build synthetic Assembly-CSharp.dll'
    Copy-Item -LiteralPath (Join-Path $asmOut 'Assembly-CSharp.dll') -Destination (Join-Path $managedDir 'Assembly-CSharp.dll')

    $gameProj = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <AssemblyName>Hearthstone</AssemblyName>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
'@
    $gameCs = @'
using System;
using System.IO;
using System.Security.Principal;

internal static class Program
{
    static int Main(string[] args)
    {
        string run = null;
        string root = null;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "-hs-native-ui-run") run = args[i + 1];
            else if (args[i] == "-hs-installer-root") root = args[i + 1];
        }
        if (string.IsNullOrEmpty(run) || string.IsNullOrEmpty(root))
        {
            Console.Error.WriteLine("Missing -hs-native-ui-run or -hs-installer-root");
            return 2;
        }
        string reports = Path.Combine(root, "reports");
        Directory.CreateDirectory(reports);
        string marker = Path.Combine(reports, "plugin-loaded.txt");
        string identity = WindowsIdentity.GetCurrent().Name;
        File.WriteAllLines(marker, new[] { run, identity });
        string grant = Path.Combine(reports, "launch-grant.txt");
        for (int i = 0; i < 100 && File.Exists(grant); i++)
            System.Threading.Thread.Sleep(100);
        System.Threading.Thread.Sleep(200);
        return 0;
    }
}
'@
    Write-Text (Join-Path $stubSrc 'game\Hearthstone.csproj') $gameProj
    Write-Text (Join-Path $stubSrc 'game\Program.cs') $gameCs
    $gameOut = Join-Path $work 'game-out'
    Invoke-Checked $Dotnet @('build', (Join-Path $stubSrc 'game\Hearthstone.csproj'), '-c', 'Release', '-p:NuGetAudit=false', '--output', $gameOut) 'Build synthetic Hearthstone.exe'
    Copy-Item -LiteralPath (Join-Path $gameOut 'Hearthstone.exe') -Destination (Join-Path $clientDir 'Hearthstone.exe')

    $bgsProj = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <AssemblyName>blizzard.bgsclient</AssemblyName>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
'@
    $bgsCs = 'public static class SyntheticBgs {}'
    Write-Text (Join-Path $stubSrc 'bgs\blizzard.bgsclient.csproj') $bgsProj
    Write-Text (Join-Path $stubSrc 'bgs\Stubs.cs') $bgsCs
    $bgsOut = Join-Path $work 'bgs-out'
    Invoke-Checked $Dotnet @('build', (Join-Path $stubSrc 'bgs\blizzard.bgsclient.csproj'), '-c', 'Release', '-p:NuGetAudit=false', '--output', $bgsOut) 'Build synthetic blizzard.bgsclient.dll'
    Copy-Item -LiteralPath (Join-Path $bgsOut 'blizzard.bgsclient.dll') -Destination (Join-Path $managedDir 'blizzard.bgsclient.dll')

    Write-AsciiBytes (Join-Path $clientDir 'UnityPlayer.dll') 'synthetic-unityplayer'
    $company = 'Blizzard ' + 'Entertainment'
    Write-AsciiBytes (Join-Path $clientDir 'Hearthstone_Data\globalgamemanagers') "header-$company-footer"
    Write-AsciiBytes (Join-Path $clientDir 'Hearthstone_Data\app.info') "$company`nHearthstone"

    $testedClientPath = Join-Path $work 'smoke-tested-client.json'
    $testedClient = [ordered]@{
        schema = 1
        version = '37.0.0'
        build = '123456'
        files = [ordered]@{
            'Hearthstone.exe' = Get-Sha256Upper (Join-Path $clientDir 'Hearthstone.exe')
            'UnityPlayer.dll' = Get-Sha256Upper (Join-Path $clientDir 'UnityPlayer.dll')
            'Hearthstone_Data/Managed/Assembly-CSharp.dll' = Get-Sha256Upper (Join-Path $managedDir 'Assembly-CSharp.dll')
            'Hearthstone_Data/Managed/blizzard.bgsclient.dll' = Get-Sha256Upper (Join-Path $managedDir 'blizzard.bgsclient.dll')
        }
    }
    Write-Text $testedClientPath ($testedClient | ConvertTo-Json -Depth 4)

    $bindingsPath = Join-Path $work 'smoke-client-bindings.txt'
    $bindingsText = @(
        "T`tAssembly-CSharp`tNetwork`t`t",
        "M`tAssembly-CSharp`tNetwork`tget_BranchName`tSystem.String()",
        "F`tAssembly-CSharp`tNetwork`tCosmeticVersion`t*"
    ) -join "`n"
    Write-Text $bindingsPath ($bindingsText + "`n")

    Write-Host '=== [2/8] Building throwaway keys, launcher, and Inno Setup 6.4.3 ==='
    $testsProj = Join-Path $repoRoot 'installer\SoloStone.Launcher.Tests\SoloStone.Launcher.Tests.csproj'
    Invoke-Checked $Dotnet @('build', $testsProj, '-c', 'Release', '-p:NuGetAudit=false') 'Build SoloStone.Launcher.Tests'

    $keysDir = Join-Path $work 'keys'
    $rootPub = (& $Dotnet run --project $testsProj -c Release --no-build -- tool keygen $keysDir root | Out-String).Trim()
    Assert-True ($LASTEXITCODE -eq 0 -and $rootPub.StartsWith('RW')) 'Generate throwaway root key'
    $signingPub = (& $Dotnet run --project $testsProj -c Release --no-build -- tool keygen $keysDir signing | Out-String).Trim()
    Assert-True ($LASTEXITCODE -eq 0 -and $signingPub.StartsWith('RW')) 'Generate throwaway signing key'

    $launcherProj = Join-Path $repoRoot 'installer\SoloStone.Launcher\SoloStone.Launcher.csproj'
    function Build-SmokeLauncher([string]$DestDir, [string]$InfoVersion) {
        Invoke-Checked $Dotnet @(
            'build', $launcherProj, '-c', 'Release', '-p:NuGetAudit=false',
            '--output', $DestDir,
            "-p:SoloStoneRootKey=$rootPub",
            "-p:SoloStoneSigningKey=$signingPub",
            '-p:SoloStoneRepo=KeyStarr/SoloStone',
            '-p:SoloStoneSeqFloor=0',
            '-p:SoloStoneSmokeBuild=true',
            "-p:InformationalVersion=$InfoVersion",
            "-p:TestedClientFile=$testedClientPath",
            "-p:ClientBindingsFile=$bindingsPath"
        ) "Build SoloStone.Launcher ($InfoVersion)"
    }
    $launcher081 = Join-Path $work 'launcher-build-0.8.1'
    $launcherPt1 = Join-Path $work 'launcher-build-0.9.0-playtest.1'
    $launcherPt2 = Join-Path $work 'launcher-build-0.9.0-playtest.2'
    Build-SmokeLauncher $launcher081 '0.8.1'
    Build-SmokeLauncher $launcherPt1 '0.9.0-playtest.1'
    Build-SmokeLauncher $launcherPt2 '0.9.0-playtest.2'

    $exeHash081 = Get-Sha256Upper (Join-Path $launcher081 'SoloStone.exe')
    $exeHashPt1 = Get-Sha256Upper (Join-Path $launcherPt1 'SoloStone.exe')
    $exeHashPt2 = Get-Sha256Upper (Join-Path $launcherPt2 'SoloStone.exe')
    Assert-True (($exeHash081 -ne $exeHashPt1) -and ($exeHashPt1 -ne $exeHashPt2) -and ($exeHash081 -ne $exeHashPt2)) "Expected 3 distinct SoloStone.exe hashes across versions, got $exeHash081 / $exeHashPt1 / $exeHashPt2"

    $preflightClient = Invoke-ProcessWait (Join-Path $launcher081 'SoloStone.exe') "check-client --source `"$clientDir`" --json"
    Assert-True ($preflightClient.ExitCode -eq 0) "check-client failed ($($preflightClient.ExitCode)): $($preflightClient.StdOut) $($preflightClient.StdErr)"
    Assert-True (($preflightClient.StdOut -match '"verdict"\s*:\s*"Allow"') -and ($preflightClient.StdOut -match '"exact"\s*:\s*true')) "Unexpected check-client verdict: $($preflightClient.StdOut) $($preflightClient.StdErr)"
    Write-Host "Pre-flight check-client passed: $($preflightClient.StdOut.Trim())"

    $packagesDir = Join-Path $work 'packages'
    Invoke-Checked $Dotnet @('restore', (Join-Path $repoRoot 'installer\InnoSetup.proj'), '--packages', $packagesDir, '-p:NuGetAudit=false') 'Restore Tools.InnoSetup 6.4.3'
    $isccMatches = @(Get-ChildItem -LiteralPath (Join-Path $packagesDir 'tools.innosetup\6.4.3') -Filter 'ISCC.exe' -Recurse)
    Assert-True ($isccMatches.Count -eq 1) "Expected exactly 1 ISCC.exe, found $($isccMatches.Count)"
    $iscc = $isccMatches[0].FullName

    Write-Host '=== [3/8] Building Setup exes (0.8.1, 0.9.0-playtest.1) and signed .ssupdate (0.9.0-playtest.2) ==='
    $b081 = Join-Path $work 'bundle-0.8.1'
    $bPt1 = Join-Path $work 'bundle-0.9.0-playtest.1'
    $bPt2 = Join-Path $work 'bundle-0.9.0-playtest.2'
    New-Bundle $launcher081 $b081 '0.8.1' 29 'v081'
    New-Bundle $launcherPt1 $bPt1 '0.9.0-playtest.1' 34 'v090pt1'
    New-Bundle $launcherPt2 $bPt2 '0.9.0-playtest.2' 34 'v090pt2'

    $issPath = Join-Path $repoRoot 'installer\SoloStone.iss'
    Invoke-Checked $iscc @('/DAppVersion=0.8.1', "/DStageDir=$b081", '/DSetupBase=SoloStone-Setup-0.8.1', "/O$outDir", $issPath) 'Compile SoloStone-Setup-0.8.1.exe'
    Invoke-Checked $iscc @('/DAppVersion=0.9.0-playtest.1', "/DStageDir=$bPt1", '/DSetupBase=SoloStone-Setup-0.9.0-playtest.1', "/O$outDir", $issPath) 'Compile SoloStone-Setup-0.9.0-playtest.1.exe'

    $zipPt2 = Join-Path $outDir 'SoloStone-0.9.0-playtest.2.zip'
    New-ForwardSlashZip $bPt2 $zipPt2
    $pkgDir = Join-Path $work 'pkg-pt2'
    $packScript = Join-Path $repoRoot 'installer\pack_update.py'
    Invoke-Checked $Python @($packScript, 'prepare', '--zip', $zipPt2, '--out', $pkgDir) 'pack_update.py prepare'
    $manifestPt2 = Join-Path $pkgDir 'package.json'
    $sigPt2 = Join-Path $pkgDir 'package.json.minisig'
    Invoke-Checked $Dotnet @('run', '--project', $testsProj, '-c', 'Release', '--no-build', '--', 'tool', 'sign', (Join-Path $keysDir 'signing.key'), $manifestPt2, 'file:package.json version:0.9.0-playtest.2', $sigPt2) 'Sign package.json'
    $ssupdatePt2 = Join-Path $outDir 'SoloStone-0.9.0-playtest.2.ssupdate'
    Invoke-Checked $Python @($packScript, 'pack', '--zip', $zipPt2, '--manifest', $manifestPt2, '--sig', $sigPt2, '--out', $ssupdatePt2) 'pack_update.py pack'

    Write-Host '=== [4/8] Checking Windows Firewall and installing 0.8.1 via Setup.exe ==='
    foreach ($profile in Get-NetFirewallProfile) {
        Write-Host "Firewall profile $($profile.Name): Enabled=$($profile.Enabled)"
        $originalFirewallProfiles[$profile.Name] = [bool]$profile.Enabled
    }
    $disabled = @($originalFirewallProfiles.GetEnumerator() | Where-Object { -not $_.Value } | ForEach-Object { $_.Key })
    if ($disabled.Count -gt 0) {
        Write-Host "Enabling firewall profiles for smoke test: $($disabled -join ', ')"
        Set-NetFirewallProfile -Profile $disabled -Enabled True
    }

    $setup081 = Join-Path $outDir 'SoloStone-Setup-0.8.1.exe'
    $setup081Log = Join-Path $work 'setup-0.8.1.log'
    $setup081Exit = Invoke-InnoWait $setup081 @('/SILENT', '/SUPPRESSMSGBOXES', "/SOURCE=`"$clientDir`"", "/LOG=`"$setup081Log`"") 'SoloStone-Setup-0.8.1.exe'
    Assert-True ($setup081Exit -eq 0) "SoloStone-Setup-0.8.1.exe exited $setup081Exit"

    Assert-True (Test-Path -LiteralPath (Join-Path $root 'install.json')) 'install.json exists after 0.8.1 install'
    Assert-True (Test-Path -LiteralPath (Join-Path $root 'app\SoloStone.exe')) 'app\SoloStone.exe exists'
    Assert-True ((Get-Sha256Upper (Join-Path $root 'app\SoloStone.exe')) -eq $exeHash081) 'installed SoloStone.exe matches 0.8.1 hash'
    Assert-True (Test-Path -LiteralPath (Join-Path $root 'app\unins000.exe')) 'app\unins000.exe exists'
    Assert-True (Test-Path -LiteralPath (Join-Path $root 'app\.solostone-app')) 'app\.solostone-app exists'
    Assert-True (Test-Path -LiteralPath (Join-Path $root 'client\Hearthstone.exe')) 'client\Hearthstone.exe exists'
    $rec081 = Read-Json (Join-Path $root 'install.json')
    Assert-True ($rec081.releaseVersion -eq '0.8.1') "Expected releaseVersion 0.8.1, got $($rec081.releaseVersion)"

    $clientBeforeStamp = (Get-Item -LiteralPath (Join-Path $root 'client\Hearthstone.exe')).LastWriteTimeUtc
    $uninsBeforeHash = Get-Sha256Upper (Join-Path $root 'app\unins000.exe')

    $saveFile = Join-Path $root 'saves\profile.xml'
    function Write-Profile([int]$SchemaVersion) {
        $xml = "<LocalProfileData><Version>$SchemaVersion</Version><PackRevealPending>false</PackRevealPending><ClassXp><LocalClassXp /></ClassXp><PackCounters><LocalPackProgress /></PackCounters><NextCustomDeckId>1</NextCustomDeckId></LocalProfileData>"
        Write-Text $saveFile $xml
    }
    Write-Profile 29

    $captureExe = $null
    if (-not [string]::IsNullOrWhiteSpace($ScreenshotDir)) {
        New-Item -ItemType Directory -Path $ScreenshotDir -Force | Out-Null
        $capProj = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net48</TargetFramework>
    <AssemblyName>SmokeCapture</AssemblyName>
    <LangVersion>latest</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies" Version="1.0.3" PrivateAssets="all" />
    <Reference Include="System.Drawing" />
  </ItemGroup>
</Project>
'@
        $capCs = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class Program
{
    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    const uint BM_CLICK = 0x00F5;
    const uint PW_RENDERFULLCONTENT = 2;

    static string GetText(IntPtr hwnd)
    {
        var sb = new StringBuilder(1024);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    static IntPtr FindMainWindow(int pid)
    {
        var p = Process.GetProcessById(pid);
        p.Refresh();
        if (p.MainWindowHandle != IntPtr.Zero && IsWindowVisible(p.MainWindowHandle))
            return p.MainWindowHandle;
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            uint wp;
            GetWindowThreadProcessId(h, out wp);
            if (wp == (uint)pid && IsWindowVisible(h) && GetWindowRect(h, out var r) && (r.Right - r.Left) > 200 && (r.Bottom - r.Top) > 200)
            {
                found = h;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static List<IntPtr> GetChildren(IntPtr parent)
    {
        var list = new List<IntPtr>();
        EnumChildWindows(parent, (h, _) => { list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    static IntPtr FindVisibleChild(IntPtr parent, string text, bool requireEnabled, bool substring)
    {
        foreach (var h in GetChildren(parent))
        {
            if (!IsWindowVisible(h)) continue;
            if (requireEnabled && !IsWindowEnabled(h)) continue;
            string t = GetText(h);
            if (substring ? t.IndexOf(text, StringComparison.Ordinal) >= 0 : string.Equals(t, text, StringComparison.Ordinal))
                return h;
        }
        return IntPtr.Zero;
    }

    static bool IsBlank(Bitmap bmp)
    {
        Color first = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
        int stepX = Math.Max(1, bmp.Width / 20);
        int stepY = Math.Max(1, bmp.Height / 20);
        for (int y = 0; y < bmp.Height; y += stepY)
            for (int x = 0; x < bmp.Width; x += stepX)
                if (bmp.GetPixel(x, y) != first) return false;
        return true;
    }

    static Bitmap Capture(IntPtr hwnd, uint flags)
    {
        GetWindowRect(hwnd, out var r);
        int w = r.Right - r.Left;
        int h = r.Bottom - r.Top;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            IntPtr hdc = g.GetHdc();
            try { PrintWindow(hwnd, hdc, flags); }
            finally { g.ReleaseHdc(hdc); }
        }
        return bmp;
    }

    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("Usage: SmokeCapture <pid> <out.png> [clickButton] [waitButton]"); return 2; }
        int pid = int.Parse(args[0]);
        string outPath = args[1];
        string clickBtn = args.Length >= 3 && !string.IsNullOrEmpty(args[2]) ? args[2] : null;
        string waitBtn = args.Length >= 4 && !string.IsNullOrEmpty(args[3]) ? args[3] : null;

        IntPtr hwnd = IntPtr.Zero;
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 25)
        {
            hwnd = FindMainWindow(pid);
            if (hwnd != IntPtr.Zero
                && FindVisibleChild(hwnd, "Play", true, false) != IntPtr.Zero)
                break;
            hwnd = IntPtr.Zero;
            Thread.Sleep(250);
        }
        if (hwnd == IntPtr.Zero)
        {
            Console.Error.WriteLine("Launcher window did not become ready in time.");
            var seen = FindMainWindow(pid);
            if (seen != IntPtr.Zero)
            {
                Console.Error.WriteLine("MainWindow title='" + GetText(seen) + "' children:");
                foreach (var c in GetChildren(seen))
                    if (IsWindowVisible(c))
                        Console.Error.WriteLine("  enabled=" + IsWindowEnabled(c) + " text='" + GetText(c) + "'");
            }
            return 1;
        }
        SetForegroundWindow(hwnd);
        Thread.Sleep(1200);

        if (clickBtn != null)
        {
            IntPtr btn = FindVisibleChild(hwnd, clickBtn, true, false);
            if (btn == IntPtr.Zero) { Console.Error.WriteLine("Button not found/enabled: " + clickBtn); return 1; }
            SendMessageW(btn, BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            if (waitBtn != null)
            {
                var waitSw = Stopwatch.StartNew();
                while (waitSw.Elapsed.TotalSeconds < 20)
                {
                    if (FindVisibleChild(hwnd, waitBtn, true, false) != IntPtr.Zero) break;
                    Thread.Sleep(250);
                }
                if (FindVisibleChild(hwnd, waitBtn, true, false) == IntPtr.Zero)
                {
                    Console.Error.WriteLine("Expected button did not appear: " + waitBtn);
                    return 1;
                }
            }
            Thread.Sleep(600);
        }

        using (var bmp1 = Capture(hwnd, PW_RENDERFULLCONTENT))
        {
            if (!IsBlank(bmp1)) { bmp1.Save(outPath, ImageFormat.Png); return 0; }
        }
        using (var bmp2 = Capture(hwnd, 0))
        {
            if (IsBlank(bmp2)) { Console.Error.WriteLine("Captured image is completely blank."); return 1; }
            bmp2.Save(outPath, ImageFormat.Png);
            return 0;
        }
    }
}
'@
        Write-Text (Join-Path $stubSrc 'capture\SmokeCapture.csproj') $capProj
        Write-Text (Join-Path $stubSrc 'capture\Program.cs') $capCs
        $capOut = Join-Path $work 'cap-out'
        Invoke-Checked $Dotnet @('build', (Join-Path $stubSrc 'capture\SmokeCapture.csproj'), '-c', 'Release', '-p:NuGetAudit=false', '--output', $capOut) 'Build SmokeCapture.exe'
        $captureExe = Join-Path $capOut 'SmokeCapture.exe'
    }

    function Save-LauncherShot([string]$Name, [string]$ClickButton = '', [string]$WaitButton = '') {
        if (-not $captureExe) { return }
        Stop-StrayLaunchers $root
        $exe = Join-Path $root 'app\SoloStone.exe'
        $p = Start-Process -FilePath $exe -ArgumentList @('launch', '--root', "`"$root`"") -PassThru
        try {
            $outPng = Join-Path $ScreenshotDir $Name
            $capArgs = @([string]$p.Id, $outPng)
            if ($ClickButton) { $capArgs += $ClickButton }
            if ($WaitButton) { $capArgs += $WaitButton }
            Invoke-Checked $captureExe $capArgs "Capture screenshot $Name"
            Assert-True ((Test-Path -LiteralPath $outPng) -and ((Get-Item -LiteralPath $outPng).Length -gt 0)) "Screenshot $Name missing or empty"
            Write-Host "Captured screenshot: $Name"
        } finally {
            if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
            Stop-StrayLaunchers $root
        }
    }

    $launcherExe = Join-Path $root 'app\SoloStone.exe'
    $cfgOff = Invoke-ProcessWait $launcherExe "settings --updates off --root `"$root`" --quiet"
    Assert-True ($cfgOff.ExitCode -eq 0) "settings --updates off failed: $($cfgOff.StdErr)"
    Save-LauncherShot '01-on-0.8.1.png'

    Write-Host '=== [5/8] Live-testing real in-place upgrade (0.8.1 -> 0.9.0-playtest.1) ==='
    $setupPt1 = Join-Path $outDir 'SoloStone-Setup-0.9.0-playtest.1.exe'
    $setupPt1Log = Join-Path $work 'setup-0.9.0-playtest.1.log'
    $setupPt1Exit = Invoke-InnoWait $setupPt1 @('/SILENT', '/SUPPRESSMSGBOXES', "/LOG=`"$setupPt1Log`"") 'SoloStone-Setup-0.9.0-playtest.1.exe'
    Assert-True ($setupPt1Exit -eq 0) "SoloStone-Setup-0.9.0-playtest.1.exe exited $setupPt1Exit"

    $recPt1 = Read-Json (Join-Path $root 'install.json')
    Assert-True ($recPt1.releaseVersion -eq '0.9.0-playtest.1') "Expected releaseVersion 0.9.0-playtest.1, got $($recPt1.releaseVersion)"
    Assert-True ((Get-Sha256Upper (Join-Path $root 'app\SoloStone.exe')) -eq $exeHashPt1) 'installed SoloStone.exe replaced with 0.9.0-playtest.1 binary'
    $clientAfterStamp = (Get-Item -LiteralPath (Join-Path $root 'client\Hearthstone.exe')).LastWriteTimeUtc
    Assert-True ($clientAfterStamp -eq $clientBeforeStamp) "Client copy timestamp changed ($clientBeforeStamp -> $clientAfterStamp)"
    Assert-True (Test-Path -LiteralPath (Join-Path $root 'app\unins000.exe')) 'unins000.exe preserved across in-place upgrade'
    $uninsAfterHash = Get-Sha256Upper (Join-Path $root 'app\unins000.exe')
    Assert-True ($uninsAfterHash -eq $uninsBeforeHash) 'unins000.exe hash unchanged across in-place upgrade'

    $stableBaselinePath = Join-Path $root 'releases\.stable\baseline.json'
    Assert-True (Test-Path -LiteralPath $stableBaselinePath) 'releases\.stable\baseline.json created'
    $stableBaseline = Read-Json $stableBaselinePath
    Assert-True ($stableBaseline.version -eq '0.8.1') "Expected stable baseline 0.8.1, got $($stableBaseline.version)"
    $backups = @(Get-ChildItem -LiteralPath (Join-Path $root 'backups') -Directory -ErrorAction SilentlyContinue)
    Assert-True ($backups.Count -ge 1) 'Expected pre-playtest v29 save backup in backups\'

    $launcherExe = Join-Path $root 'app\SoloStone.exe'
    $launchPt1 = Invoke-ProcessWait $launcherExe "launch --quiet --root `"$root`""
    Assert-True ($launchPt1.ExitCode -eq 0) "launch 0.9.0-playtest.1 failed ($($launchPt1.ExitCode)): $($launchPt1.StdOut) $($launchPt1.StdErr)"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $root 'updates\journal.json'))) 'journal.json removed after launch confirmed 0.9.0-playtest.1'
    Assert-True (Test-Path -LiteralPath $stableBaselinePath) 'stable baseline preserved after confirming 0.9.0-playtest.1'
    Save-LauncherShot '02-upgraded-to-playtest1.png'

    Write-Profile 34

    Write-Host '=== [6/8] Live-testing signed .ssupdate update (0.9.0-playtest.1 -> 0.9.0-playtest.2) ==='
    $updRes = Invoke-ProcessWait $launcherExe "update-file --file `"$ssupdatePt2`" --root `"$root`" --quiet"
    Assert-True ($updRes.ExitCode -eq 0) "update-file failed ($($updRes.ExitCode)): $($updRes.StdOut) $($updRes.StdErr)"

    Wait-Until {
        if (-not (Test-Path -LiteralPath (Join-Path $root 'install.json'))) { return $false }
        $r = Read-Json (Join-Path $root 'install.json')
        if ($r.releaseVersion -ne '0.9.0-playtest.2') { return $false }
        $jp = Join-Path $root 'updates\journal.json'
        if (-not (Test-Path -LiteralPath $jp)) { return $false }
        $j = Read-Json $jp
        return ($j.phase -eq 'Swapped')
    } 60 'update-file swap to 0.9.0-playtest.2'
    Stop-StrayLaunchers $root
    Assert-True ((Get-Sha256Upper (Join-Path $root 'app\SoloStone.exe')) -eq $exeHashPt2) 'installed SoloStone.exe replaced with 0.9.0-playtest.2 binary'

    $launchPt2 = Invoke-ProcessWait $launcherExe "launch --quiet --root `"$root`""
    Assert-True ($launchPt2.ExitCode -eq 0) "launch 0.9.0-playtest.2 failed ($($launchPt2.ExitCode)): $($launchPt2.StdOut) $($launchPt2.StdErr)"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $root 'updates\journal.json'))) 'journal.json removed after launch confirmed 0.9.0-playtest.2'
    $stableAfterPt2 = Read-Json $stableBaselinePath
    Assert-True ($stableAfterPt2.version -eq '0.8.1') "Expected stable baseline still 0.8.1, got $($stableAfterPt2.version)"
    Save-LauncherShot '03-updated-to-playtest2.png'
    Save-LauncherShot '04-return-blocked-v34-backup-offered.png' 'Return to 0.8.1' 'Restore old saves & return to 0.8.1'

    Write-Host '=== [7/8] Live-testing return-to-stable (0.9.0-playtest.2 -> 0.8.1) with save-schema protection ==='
    $statusRes = Invoke-ProcessWait $launcherExe "status --json --root `"$root`""
    Assert-True ($statusRes.ExitCode -eq 0) "status --json failed: $($statusRes.StdErr)"
    Assert-True ($statusRes.StdOut -match '"stableReturnVersion"\s*:\s*"0\.8\.1"') "status --json missing stableReturnVersion 0.8.1: $($statusRes.StdOut)"

    $rtsBlocked = Invoke-ProcessWait $launcherExe "return-to-stable --root `"$root`" --quiet"
    Assert-True ($rtsBlocked.ExitCode -ne 0) "Expected return-to-stable to refuse v34 save, got exit 0: $($rtsBlocked.StdOut)"
    $rtsText = "$($rtsBlocked.StdOut)`n$($rtsBlocked.StdErr)"
    Assert-True ($rtsText -match 'restore-backup --id ([A-Za-z0-9._-]+) --return-stable') "Unexpected return-to-stable refusal output: $rtsText"
    $backupId = $Matches[1]
    Write-Host "Using offered pre-playtest backup ID: $backupId"

    $restoreRes = Invoke-ProcessWait $launcherExe "restore-backup --id $backupId --return-stable --root `"$root`" --quiet"
    Assert-True ($restoreRes.ExitCode -eq 0) "restore-backup --return-stable failed ($($restoreRes.ExitCode)): $($restoreRes.StdOut) $($restoreRes.StdErr)"

    $rtsOk = Invoke-ProcessWait $launcherExe "return-to-stable --root `"$root`" --quiet"
    Assert-True ($rtsOk.ExitCode -eq 0) "return-to-stable failed ($($rtsOk.ExitCode)): $($rtsOk.StdOut) $($rtsOk.StdErr)"

    Wait-Until {
        if (-not (Test-Path -LiteralPath (Join-Path $root 'install.json'))) { return $false }
        $r = Read-Json (Join-Path $root 'install.json')
        return ($r.releaseVersion -eq '0.8.1') -and
            (-not (Test-Path -LiteralPath (Join-Path $root 'updates\journal.json'))) -and
            (-not (Test-Path -LiteralPath (Join-Path $root 'releases\.stable')))
    } 60 'return-to-stable completion back to 0.8.1'
    Stop-StrayLaunchers $root
    Assert-True ((Get-Sha256Upper (Join-Path $root 'app\SoloStone.exe')) -eq $exeHash081) 'installed SoloStone.exe restored to 0.8.1 binary'

    $restoredSave = Get-Content -LiteralPath $saveFile -Raw
    Assert-True ($restoredSave -match '<Version>29</Version>') "Expected restored save version 29, got: $restoredSave"

    $launch081 = Invoke-ProcessWait $launcherExe "launch --quiet --root `"$root`""
    Assert-True ($launch081.ExitCode -eq 0) "launch 0.8.1 after return-to-stable failed ($($launch081.ExitCode)): $($launch081.StdOut) $($launch081.StdErr)"
    Save-LauncherShot '05-returned-to-0.8.1.png'

    Write-Host '=== [8/8] Live-testing real unins000.exe /SILENT uninstall ==='
    $uninstLog = Join-Path $work 'uninstall.log'
    $uninstExit = Invoke-InnoWait (Join-Path $root 'app\unins000.exe') @('/SILENT', '/SUPPRESSMSGBOXES', "/LOG=`"$uninstLog`"") 'unins000.exe'
    Assert-True ($uninstExit -eq 0) "unins000.exe exited $uninstExit"

    Wait-Until {
        (-not (Test-Path -LiteralPath (Join-Path $root 'app'))) -and
        (-not (Test-Path -LiteralPath (Join-Path $root 'client')))
    } 30 'app and client folders removed by unins000.exe'

    Assert-True (Test-Path -LiteralPath $saveFile) 'profile.xml preserved after uninstall'
    $finalSave = Get-Content -LiteralPath $saveFile -Raw
    Assert-True ($finalSave -match '<Version>29</Version>') "Expected preserved save version 29 after uninstall, got: $finalSave"

    Write-Host 'PASS: Windows installer smoke test completed cleanly.'
}
catch {
    Write-Host "::error::$($_.Exception.Message)"
    foreach ($logPath in @(
        (Join-Path $root 'reports\installer.log'),
        (Join-Path $work 'setup-0.8.1.log'),
        (Join-Path $work 'setup-0.9.0-playtest.1.log'),
        (Join-Path $work 'uninstall.log')
    )) {
        if (Test-Path -LiteralPath $logPath) {
            Write-Host "--- LOG: $logPath ---"
            Get-Content -LiteralPath $logPath -Tail 120 | ForEach-Object { Write-Host $_ }
        }
    }
    throw
}
finally {
    Stop-StrayLaunchers $root
    if ($originalFirewallProfiles.Count -gt 0) {
        $toDisable = @($originalFirewallProfiles.GetEnumerator() | Where-Object { -not $_.Value } | ForEach-Object { $_.Key })
        if ($toDisable.Count -gt 0) {
            Set-NetFirewallProfile -Profile $toDisable -Enabled False -ErrorAction SilentlyContinue
        }
    }
    if (Test-Path -LiteralPath $root) {
        Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $work) {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}
