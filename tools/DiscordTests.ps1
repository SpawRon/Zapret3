$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    . .\Build.ps1
    Invoke-Compiler (@('/target:exe', '/out:build\DiscordTests.exe', '/main:Z3.DiscordOffline', 'tools\DiscordTests.cs') + $desktop)
    & .\build\DiscordTests.exe
    if ($LASTEXITCODE) { throw 'Discord offline tests failed.' }
}
finally { Pop-Location }
