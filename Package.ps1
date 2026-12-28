$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$dist=Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($dist)
$files=@('build\Zapret3.exe','build\Zapret3.Core.exe','Start.txt','SECURITY.md','NOTICE.md','docs\LICENSE-ZapretGUI.txt')
$zip=Join-Path $dist 'Zapret3-Windows-x64.zip'
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
$lines=@($zip)+$files | ForEach-Object { "$((Get-FileHash -LiteralPath $_).Hash.ToLowerInvariant())  $(Split-Path -Leaf $_)" }
$lines | Set-Content -Encoding ascii -LiteralPath (Join-Path $dist 'SHA256SUMS.txt')
$lines
