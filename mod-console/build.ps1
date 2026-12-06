# 编译 SoloStone Mod 控制台（单文件 exe，内嵌 payload 与加密协议）
# 所有临时文件指向 D 盘，不在 C 盘留下构建垃圾
$ErrorActionPreference = 'Stop'

$src = $PSScriptRoot
$tmp = Join-Path $src '.tmp'
if (-not (Test-Path -LiteralPath $tmp)) { New-Item -ItemType Directory -Path $tmp -Force | Out-Null }
$env:TMP = $tmp
$env:TEMP = $tmp

$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = 'C:\Program Files\dotnet\sdk\9.0.306\Roslyn\bincore\csc.dll'
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'

$refs = @(
    'mscorlib.dll', 'System.dll', 'System.Core.dll', 'System.Drawing.dll',
    'System.Windows.Forms.dll', 'System.IO.Compression.dll',
    'System.IO.Compression.FileSystem.dll'
) | ForEach-Object { '/r:"' + (Join-Path $fw $_) + '"' }

$common = @(
    '/nologo', '/nostdlib+', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001', '/debug-'
) + $refs

# ── 0) 回填资源哈希到 Seal.cs（payload / 协议 / 提示）──
function Get-Sha([string]$p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant() }
$sealPath = Join-Path $src 'Seal.cs'
$payloadSha = Get-Sha (Join-Path $src 'payload.zip')
$licenseSha = Get-Sha (Join-Path $src 'license.bin')
$licenseEnSha = Get-Sha (Join-Path $src 'license.en.bin')
$noticeSha = Get-Sha (Join-Path $src 'notice.bin')
$noticeEnSha = Get-Sha (Join-Path $src 'notice.en.bin')
$sealText = [IO.File]::ReadAllText($sealPath, [Text.Encoding]::UTF8)
$sealText = [regex]::Replace($sealText, 'public const string PayloadSha = "[0-9a-fA-F]{64}"', 'public const string PayloadSha = "' + $payloadSha + '"')
$sealText = [regex]::Replace($sealText, 'public const string LicenseSha = "[0-9a-fA-F]{64}"', 'public const string LicenseSha = "' + $licenseSha + '"')
$sealText = [regex]::Replace($sealText, 'public const string LicenseEnSha = "[0-9a-fA-F]{64}"', 'public const string LicenseEnSha = "' + $licenseEnSha + '"')
$sealText = [regex]::Replace($sealText, 'public const string NoticeSha = "[0-9a-fA-F]{64}"', 'public const string NoticeSha = "' + $noticeSha + '"')
$sealText = [regex]::Replace($sealText, 'public const string NoticeEnSha = "[0-9a-fA-F]{64}"', 'public const string NoticeEnSha = "' + $noticeEnSha + '"')
[IO.File]::WriteAllText($sealPath, $sealText, (New-Object Text.UTF8Encoding($false)))

# GUI（输出到 mod-console 的上级目录）
$out = Join-Path (Split-Path $src -Parent) 'SoloStone Mod 控制台.exe'
$icon = Join-Path $src 'app.ico'
if (-not (Test-Path -LiteralPath $icon)) {
    $icon = Join-Path (Split-Path $src -Parent) 'installer\assets\launcher.ico'
}
if (-not (Test-Path -LiteralPath $icon)) { throw "找不到图标：app.ico 或 installer/assets/launcher.ico" }
& $dotnet $csc @common '/define:SEAL_RELEASE' '/target:winexe' ('/win32icon:"' + $icon + '"') ('/out:"' + $out + '"') `
    ('/resource:"' + (Join-Path $src 'payload.zip') + '",SoloStone.payload.zip') `
    ('/resource:"' + (Join-Path $src 'license.bin') + '",SoloStone.license.bin') `
    ('/resource:"' + (Join-Path $src 'license.en.bin') + '",SoloStone.license.en.bin') `
    ('/resource:"' + (Join-Path $src 'notice.bin') + '",SoloStone.notice.bin') `
    ('/resource:"' + (Join-Path $src 'notice.en.bin') + '",SoloStone.notice.en.bin') `
    (Join-Path $src 'Core.cs') (Join-Path $src 'Secret.cs') (Join-Path $src 'Seal.cs') (Join-Path $src 'Lang.cs') (Join-Path $src 'Ui.cs') (Join-Path $src 'License.cs') (Join-Path $src 'Program.cs') (Join-Path $src 'TestCli.cs')
if ($LASTEXITCODE -ne 0) { throw "GUI 编译失败 ($LASTEXITCODE)" }

# ── 2) 回填自身文件哈希（写入 Seal.Block 的 32 字节槽位）──
$bytes = [IO.File]::ReadAllBytes($out)
$magic = [byte[]](0x53,0x53,0x45,0x4C,0x46,0x53,0x45,0x41,0x4C,0x2F,0x31,0x00,0x00,0x00,0x00,0x01)
$latin = [Text.Encoding]::GetEncoding(28591)
$idx = $latin.GetString($bytes).IndexOf($latin.GetString($magic), [StringComparison]::Ordinal)
if ($idx -lt 0) { throw "编译产物里找不到自校验槽位（Seal.Block 未被内联为连续数据）" }
$slot = $idx + 16
$copy = [byte[]]$bytes.Clone()
for ($i = 0; $i -lt 32; $i++) { $copy[$slot + $i] = 0 }
$seed = 'Solo' + 'Stone::K13' + '::EULA::' + '2026-11-17' + '::NoResale'
$sha = [Security.Cryptography.SHA256]::Create()
$key = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($seed + '|seal'))
$hmac = [Security.Cryptography.HMACSHA256]::new($key)
$digest = $hmac.ComputeHash($copy)
[Array]::Copy($digest, 0, $bytes, $slot, 32)
[IO.File]::WriteAllBytes($out, $bytes)
"seal: slot@$slot  patched"

# 命令行自检 exe（不发布，仅用于验证）
$cli = Join-Path $tmp 'solostone-install-cli.exe'
& $dotnet $csc @common '/target:exe' ('/out:"' + $cli + '"') `
    ('/resource:"' + (Join-Path $src 'payload.zip') + '",SoloStone.payload.zip') `
    ('/resource:"' + (Join-Path $src 'license.bin') + '",SoloStone.license.bin') `
    (Join-Path $src 'Core.cs') (Join-Path $src 'TestCli.cs') (Join-Path $src 'CliMain.cs')
if ($LASTEXITCODE -ne 0) { throw "CLI 编译失败 ($LASTEXITCODE)" }

"built:"
Get-Item -LiteralPath $out, $cli | Select-Object FullName, @{n='MB';e={[math]::Round($_.Length/1MB,2)}} | Format-Table -AutoSize
