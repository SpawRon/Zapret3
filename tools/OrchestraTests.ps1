$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    . .\Build.ps1
    Invoke-Compiler (@('/target:exe', '/out:build\OrchestraTests.exe', '/main:Z3.OrchestraTests', 'tools\OrchestraTests.cs') + $desktop)
    & .\build\OrchestraTests.exe
    if ($LASTEXITCODE) { throw 'Offline orchestra tests failed.' }
}
finally { Pop-Location }
