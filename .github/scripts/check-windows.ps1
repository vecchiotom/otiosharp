param([Parameter(Mandatory = $true)][string]$Library)

$ErrorActionPreference = 'Stop'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$dumpbin = & $vswhere -latest -products * -find 'VC\Tools\MSVC\**\bin\Hostx64\x64\dumpbin.exe' | Select-Object -First 1
if (-not $dumpbin) { throw 'dumpbin.exe not found' }

$exports = & $dumpbin /nologo /exports $Library
$names = $exports | ForEach-Object {
    if ($_ -match '^\s+\d+\s+[0-9A-F]+\s+[0-9A-F]{8}\s+(\S+)') { $Matches[1] }
}
Write-Host "exports: $($names -join ' ')"
if (-not $names) { throw 'no exports found' }
$unexpected = $names | Where-Object { $_ -notlike 'otio_*' }
if ($unexpected) { throw "unexpected exports: $($unexpected -join ' ')" }

$headers = (& $dumpbin /nologo /headers $Library) -join "`n"
foreach ($flag in 'Dynamic base', 'NX compatible', 'High Entropy Virtual Addresses', 'Control Flow Guard') {
    if ($headers -notmatch [regex]::Escape($flag)) { throw "missing header flag: $flag" }
}
if ($headers -notmatch 'CET compatible') { throw 'missing header flag: CET compatible' }
Write-Host 'windows hardening flags present'
