# 把 notice.txt / notice.en.txt 加密成 notice.bin / notice.en.bin（AES-256-CBC + HMAC-SHA256）
# 与 license 同一套算法，但使用独立的密钥种子（NOTICE 通道）
# 明文不落盘、不随程序发布；被改动 / 删除时启动器直接拒绝使用该提示
$ErrorActionPreference = 'Stop'

$jobs = @(
    @{ In = 'notice.txt';    Out = 'notice.bin';    Label = 'notice.bin' },
    @{ In = 'notice.en.txt'; Out = 'notice.en.bin'; Label = 'notice.en.bin' }
)

# 与 C# 端 Secrets.Value(1) 完全一致的种子
$seed = 'Solo' + 'Stone::K13' + '::NOTICE::' + '2026-11-29' + '::NoResale'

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
