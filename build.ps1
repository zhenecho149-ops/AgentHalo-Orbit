param([switch]$Test)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'This build needs Windows x64 with .NET Framework 4.8.' }
Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path bin | Out-Null
    $refs = 'System','System.Management','System.Core','System.Drawing','System.Windows.Forms',
        'System.Web.Extensions','Microsoft.CSharp','WPF\WindowsBase','WPF\PresentationCore',
        'WPF\PresentationFramework','System.Xaml'
    $options = @('/nologo','/optimize+','/platform:anycpu','/codepage:65001','/utf8output')
    $options += $refs | ForEach-Object { "/reference:$fx\$_.dll" }
    $options += '/resource:assets\zh.json,CodexHalo.locales.zh.json',
        '/resource:assets\en.json,CodexHalo.locales.en.json',
        '/resource:assets\workbuddy.png,AgentHalo.WorkBuddyIcon'
    $files = @(Get-ChildItem -LiteralPath src -Filter *.cs -File -Recurse |
        Sort-Object FullName | ForEach-Object { $_.FullName })
    & $csc @options /target:winexe /main:CodexHalo.Program /out:bin\AgentHalo.exe /win32manifest:assets\app.manifest /win32icon:assets\agent-halo-app-icon.ico @files
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    Copy-Item -LiteralPath LICENSE -Destination bin
    if ($Test) {
        & $csc @options /target:exe /main:RemoteWorkTests /out:bin\OrbitTests.exe @files tests\RemoteWorkTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & .\bin\OrbitTests.exe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
} finally { Pop-Location }
