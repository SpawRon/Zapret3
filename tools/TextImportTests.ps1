$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    . .\Build.ps1
    Invoke-Compiler (@('/target:exe', '/out:build\TextImport.exe', '/main:Z3.TextImportTests', 'tools\TextImportTests.cs') + $desktop)
    & .\build\TextImport.exe
    if ($LASTEXITCODE) { throw 'Text import tests failed' }
} finally { Pop-Location }
