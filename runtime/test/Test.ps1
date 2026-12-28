# Standalone offline checks on Windows x64, no GUI, UAC, driver or network access.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$work = Join-Path $PSScriptRoot ('check-' + [Guid]::NewGuid().ToString('N'))
$program = Join-Path $work 'Tests.exe'
$files = @(
    'shared\Contract.cs'
    'runtime\Profiles.cs'
    'runtime\Session.cs'
    'runtime\Metrics.cs'
    'runtime\Job.cs'
    'runtime\Worker.cs'
    'runtime\test\RuntimeTests.cs'
) | ForEach-Object { Join-Path $root $_ }

New-Item -ItemType Directory -Path $work | Out-Null
try {
    & $compiler /nologo /warnaserror /utf8output /codepage:65001 /platform:x64 /target:exe /main:Z3.RuntimeTests /r:System.Runtime.Serialization.dll "/out:$program" $files
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
    & $program
    if ($LASTEXITCODE -ne 0) { throw 'Runtime checks failed' }
} finally {
    if (Test-Path -LiteralPath $program) { Remove-Item -LiteralPath $program -Force }
    [IO.Directory]::Delete($work, $false)
}
