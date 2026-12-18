param(
    [Parameter(Mandatory=$true)][string]$Inputs,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$expected = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'local-bindings.txt') -Encoding UTF8)
$bindings = @{}
foreach ($row in Get-Content -LiteralPath (Join-Path $Inputs 'effects.tsv') -Encoding UTF8) {
    $pair = $row.Split([char]9)
    if ($pair.Count -ne 2 -or $pair[0] -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or
        $pair[1] -cnotmatch '^[A-Za-z0-9_./-]+:[0-9a-fA-F]{32}$' -or $bindings.ContainsKey($pair[0])) {
        throw 'Invalid or duplicate entry in effects.tsv.'
    }
    $bindings[$pair[0]] = $pair[1]
}
if ($expected.Count -ne $bindings.Count -or @($expected | Where-Object { !$bindings.ContainsKey($_) }).Count -ne 0) {
    throw 'The local bindings must match local-bindings.txt.'
}
$lines = @('namespace SoloStoneMods.Duels {', '    internal static class LocalClientBindings {')
foreach ($key in ($expected | Sort-Object)) {
    $lines += '        internal const string ' + $key + ' = "' + $bindings[$key] + '";'
}
$lines += '    }', '}'
$file = Join-Path $OutputDirectory 'LocalClientBindings.g.cs'
if (Test-Path -LiteralPath $file) {
    $existing = @(Get-Content -LiteralPath $file -Encoding UTF8)
    if (($existing -join "`n") -cne ($lines -join "`n")) { throw 'Choose a clean output directory or retain the existing matching binding file.' }
}
else { Set-Content -LiteralPath $file -Value $lines -Encoding UTF8 }
(Get-Item -LiteralPath $file).FullName
