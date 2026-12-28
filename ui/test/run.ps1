$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..\..')
try {
    $fw = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    & "$fw\csc.exe" /nologo /target:exe /platform:x64 /langversion:5 /warn:4 `
        "/lib:$fw\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Runtime.Serialization.dll,System.Xml.dll `
        /out:ui\test\check.exe shared\Contract.cs runtime\Profiles.cs app\Kit.cs app\Library.cs ui\*.cs ui\test\Check.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
    & '.\ui\test\check.exe'
    if ($LASTEXITCODE -ne 0) { throw "Checks failed" }
} finally { Pop-Location }
