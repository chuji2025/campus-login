param([string]$TestGroup = '', [switch]$Release, [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$referencesRoot = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path -LiteralPath $compiler)) { throw 'C# compiler missing. Install the .NET Framework developer tools.' }
if (-not (Test-Path -LiteralPath (Join-Path $referencesRoot 'mscorlib.dll'))) { throw '.NET Framework 4.7.2 developer reference assemblies are required to build (not to run).' }
$buildOutput = Join-Path $projectRoot 'bin'
New-Item -ItemType Directory -Force -Path $buildOutput | Out-Null
$options = @('/nologo','/noconfig','/nostdlib+','/langversion:5','/platform:anycpu','/warn:4','/warnaserror+','/optimize+','/utf8output')
foreach ($assembly in @('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.Security','System.Web.Extensions','System.ServiceProcess','System.Xml')) {
    $options += '/reference:' + (Join-Path $referencesRoot ($assembly + '.dll'))
}
$sources = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Filter '*.cs' -ErrorAction SilentlyContinue | ForEach-Object FullName)
$hotspotScript = Join-Path $projectRoot 'src\Hotspot.ps1'
if (Test-Path -LiteralPath $hotspotScript) { $options += '/resource:' + $hotspotScript + ',CampusLogin.Hotspot.ps1' }
if ($Release -or -not $TestGroup -or $TestGroup -in @('all','process')) {
    $appExe = Join-Path $buildOutput 'CampusLogin.exe'
    $icon = Join-Path $projectRoot 'src\CampusLogin.ico'
    $iconOption = @()
    if (Test-Path -LiteralPath $icon) { $iconOption = @('/win32icon:' + $icon) }
    & $compiler @options /target:winexe /main:CampusLogin.Program ('/win32manifest:' + (Join-Path $projectRoot 'src\app.manifest')) @iconOption ('/out:' + $appExe) @sources
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'src\App.config') -Destination ($appExe + '.config') -Force
    if ($OutputDirectory) {
        New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
        Copy-Item -LiteralPath $appExe,($appExe + '.config') -Destination $OutputDirectory -Force
    }
    Write-Output ('Built: ' + $appExe)
}

if ($TestGroup) {
    $testExe = Join-Path $buildOutput 'CampusLogin.Tests.exe'
    $testSources = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'tests') -Filter '*.cs' | ForEach-Object FullName)
    & $compiler @options /target:exe /main:CampusLogin.Tests.TestRunner ('/out:' + $testExe) @sources @testSources
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & $testExe $TestGroup
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    if ($TestGroup -in @('all','hotspot','hotspot-readiness')) {
        $windowsPowerShell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
        & $windowsPowerShell -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $projectRoot 'tests\HotspotScriptTests.ps1')
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
