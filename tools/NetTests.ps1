$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    . .\Build.ps1
    Invoke-Compiler (@('/target:exe','/out:build\NetTests.exe','/main:Z3.NetOffline','tools\NetTests.cs') + $desktop)
    & .\build\NetTests.exe
    if ($LASTEXITCODE) { throw 'Offline network tool tests failed.' }
}
finally { Pop-Location }
