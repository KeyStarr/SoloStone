# 采集当前已安装的服务端文件 -> payload.zip（内含 manifest.json）
# 只含服务端覆盖文件，绝不含 saves / Logs / cache / .bak / 游戏本体
# 用法：powershell -File build-payload.ps1 [-Root <客户端目录>]，默认取本脚本所在目录的上级（游戏根目录）
param(
    [string]$Root = ''
)
$ErrorCopy = $ErrorActionPreference
$ErrorActionPreference = 'Stop'

$root = if ($Root) { $Root } else { Split-Path $PSScriptRoot -Parent }
$outDir = $PSScriptRoot
$tmpDir = Join-Path $outDir '.tmp'
$zipPath = Join-Path $outDir 'payload.zip'

# 显式白名单，避免把任何多余文件带进安装包
$files = @()
$files += @(Get-ChildItem -LiteralPath (Join-Path $root 'BepInEx\core') -Filter *.dll | ForEach-Object { 'BepInEx/core/' + $_.Name })
$files += @(
    'BepInEx/plugins/SabberStoneCore.dll',
    'BepInEx/plugins/SoloStone.Plugin.dll',
    'BepInEx/config/BepInEx.cfg',
    'BepInEx/config/solostone.plugin.cfg'
)
$files += @(Get-ChildItem -LiteralPath (Join-Path $root 'BepInEx\unstripped_corlib') -Filter *.dll | ForEach-Object { 'BepInEx/unstripped_corlib/' + $_.Name })
$files += @('winhttp.dll', 'doorstop_config.ini', 'client.config', '.solostone-client')

$entries = @()
foreach ($rel in $files) {
    $full = Join-Path $root ($rel -replace '/', '\')
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "缺少服务端文件：$rel" }
    $item = Get-Item -LiteralPath $full -Force
    $entries += [PSCustomObject]@{
        path   = $rel
        size   = [int64]$item.Length
        sha256 = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

$manifest = [PSCustomObject]@{
    schema  = 1
    package = [PSCustomObject]@{
        name        = 'SoloStone 服务端 · 卡拉赞 13/13'
        version     = '20261117-karazhan13'
        builtUtc    = (Get-Date).ToUniversalTime().ToString('o')
        source      = "$root 已安装状态快照"
        gameVersion = '37.0.0.254477'
        port        = 1119
        executable  = 'Hearthstone.exe'
        fileCount   = $entries.Count
    }
    files   = $entries
}

if (-not (Test-Path -LiteralPath $tmpDir)) { New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null }
$manifestPath = Join-Path $tmpDir 'manifest.json'
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))

# 机器可读清单（TSV，安装器解析用）
$tsv = New-Object System.Text.StringBuilder
[void]$tsv.AppendLine('#name' + "`t" + $manifest.package.name)
[void]$tsv.AppendLine('#version' + "`t" + $manifest.package.version)
[void]$tsv.AppendLine('#game' + "`t" + $manifest.package.gameVersion)
[void]$tsv.AppendLine('#port' + "`t" + $manifest.package.port)
[void]$tsv.AppendLine('#exe' + "`t" + $manifest.package.executable)
[void]$tsv.AppendLine('#built' + "`t" + $manifest.package.builtUtc)
foreach ($e in $entries) {
    [void]$tsv.AppendLine($e.path + "`t" + $e.size + "`t" + $e.sha256)
}
$tsvPath = Join-Path $tmpDir 'manifest.tsv'
[IO.File]::WriteAllText($tsvPath, $tsv.ToString(), (New-Object Text.UTF8Encoding($false)))

if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
try {
    # 先写清单
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $manifestPath, 'manifest.json', [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $tsvPath, 'manifest.tsv', [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    foreach ($rel in $files) {
        $full = Join-Path $root ($rel -replace '/', '\')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $full, $rel, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
} finally { $zip.Dispose() }

Remove-Item -LiteralPath $tmpDir -Recurse -Force

$zipItem = Get-Item -LiteralPath $zipPath
"files: $($entries.Count)"
"zip:   $($zipItem.FullName)  $([math]::Round($zipItem.Length / 1MB, 2)) MB"
"raw:   $([math]::Round((($entries | Measure-Object -Property size -Sum).Sum) / 1MB, 2)) MB"
