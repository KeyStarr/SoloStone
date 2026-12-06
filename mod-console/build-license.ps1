# 把 license.txt / license.en.txt 加密成 license.bin / license.en.bin（AES-256-CBC + HMAC-SHA256）
# 运行时不落明文；缺少 / 篡改 / 删除该数据时启动器拒绝启动
$ErrorActionPreference = 'Stop'

$jobs = @(
    @{ In = 'license.txt';    Out = 'license.bin';    Label = 'license.bin' },
    @{ In = 'license.en.txt'; Out = 'license.en.bin'; Label = 'license.en.bin' }
)

# 与 C# 端完全一致的密钥派生（分段拼接，避免明文密钥）
$seed = 'Solo' + 'Stone::K13' + '::EULA::' + '2026-11-17' + '::NoResale'

$sha = [Security.Cryptography.SHA256]::Create()
$key = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($seed))
$macKey = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($seed + '|mac'))

foreach ($job in $jobs) {
    $src = Join-Path $PSScriptRoot $job.In
    $out = Join-Path $PSScriptRoot $job.Out
    if (-not (Test-Path -LiteralPath $src)) { throw "缺少源文件：$($job.In)" }

    $plain = [IO.File]::ReadAllText($src, [Text.Encoding]::UTF8)
    $plainBytes = [Text.Encoding]::UTF8.GetBytes($plain)

    $iv = New-Object byte[] 16
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($iv)

    $aes = [Security.Cryptography.Aes]::Create()
    $aes.Mode = [Security.Cryptography.CipherMode]::CBC
    $aes.Padding = [Security.Cryptography.PaddingMode]::PKCS7
    $aes.Key = $key
    $aes.IV = $iv
    $cipher = $aes.CreateEncryptor().TransformFinalBlock($plainBytes, 0, $plainBytes.Length)

    $ms = New-Object IO.MemoryStream
    $bw = New-Object IO.BinaryWriter($ms)
    $bw.Write([byte[]](0x53, 0x53, 0x4C, 0x41))
    $bw.Write([byte]1)
    $bw.Write($iv)
    $bw.Write($cipher)
    $bw.Flush()
    $body = $ms.ToArray()

    $hmac = [Security.Cryptography.HMACSHA256]::new($macKey)
    $all = New-Object byte[] ($body.Length + 32)
    [Array]::Copy($body, 0, $all, 0, $body.Length)
    [Array]::Copy($hmac.ComputeHash($body), 0, $all, $body.Length, 32)

    [IO.File]::WriteAllBytes($out, $all)
    "$($job.Label): $($all.Length) bytes  (plain $($plainBytes.Length) bytes)"
}
