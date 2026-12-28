param([switch]$Tests)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $framework 'csc.exe'
$wpf=Join-Path $framework 'WPF'
$refs=@("/r:$wpf\WindowsBase.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\PresentationFramework.dll","/r:System.Xaml.dll","/r:System.Drawing.dll","/r:System.Windows.Forms.dll","/r:System.Runtime.Serialization.dll","/r:System.Xml.dll","/r:System.IO.Compression.dll")
function Invoke-Compiler([string[]]$arguments) {
    & $csc /nologo /warnaserror+ /optimize+ /platform:x64 @arguments
    if($LASTEXITCODE){throw 'Compilation failed'}
}
[void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'build'))
$common=@('shared\Contract.cs','shared\Payload.cs','runtime\Metrics.cs','runtime\Profiles.cs','/r:System.Runtime.Serialization.dll','/win32icon:brand\Zapret3.ico')
Invoke-Compiler (@('/target:winexe','/out:build\Zapret3.Core.exe','/win32manifest:runtime\admin.manifest','/resource:runtime\z3-events.lua,z3-events.lua','runtime\Worker.cs','runtime\Job.cs')+$common)
$hash=(Get-FileHash -LiteralPath build\Zapret3.Core.exe).Hash
('namespace Z3 { static class Stamp { internal const string Hash="'+$hash+'"; } }') | Set-Content -LiteralPath build\Stamp.cs -Encoding ASCII
$desktop=@('/resource:brand\avatar.png,avatar.png','app\*.cs','runtime\Session.cs','ui\*.cs','build\Stamp.cs')+$refs+$common
Invoke-Compiler (@('/target:winexe','/out:build\Zapret3.exe','/win32manifest:app\ui.manifest')+$desktop)
Get-FileHash -LiteralPath build\Zapret3.exe,build\Zapret3.Core.exe | Format-Table Hash,@{n='File';e={Split-Path $_.Path -Leaf}}
if($Tests){
    Invoke-Compiler (@('/target:exe','/out:build\Offline.exe','/main:Z3.Offline','tests\Offline.cs')+$desktop)
    & .\build\Offline.exe
    if($LASTEXITCODE){throw 'Offline tests failed'}
}
