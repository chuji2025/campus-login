param([switch]$SelfTest)
$ErrorActionPreference = 'Stop'

function Read-StartupLogs {
    param([string]$Directory)
    $report = New-Object 'System.Collections.Generic.List[string]'
    foreach ($name in @('startup.previous.log', 'startup.log', 'manual.previous.log', 'manual.log')) {
        $report.Add('--- ' + $name + ' ---')
        $path = Join-Path $Directory $name
        try {
            if (Test-Path -LiteralPath $path -PathType Leaf) {
                foreach ($line in (Get-Content -LiteralPath $path -Encoding UTF8 -Tail 160)) { $report.Add([string]$line) }
            } else { $report.Add('没有此日志。') }
        } catch { $report.Add('无法读取此日志：' + $_.Exception.GetType().Name) }
    }
    return $report
}

if ($SelfTest) {
    $testDirectory = Join-Path ([IO.Path]::GetTempPath()) ('campus-collector-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $testDirectory | Out-Null
    try {
        @('FIRST_BOOT_EVIDENCE', 'ProcessStarted', 'Result=MissingNetwork') | Set-Content -LiteralPath (Join-Path $testDirectory 'startup.log') -Encoding UTF8
        'SECRET_CONFIG_MUST_NOT_BE_READ' | Set-Content -LiteralPath (Join-Path $testDirectory 'config.json') -Encoding UTF8
        $collected = (Read-StartupLogs $testDirectory) -join "`n"
        if (-not $collected.Contains('FIRST_BOOT_EVIDENCE') -or -not $collected.Contains('Result=MissingNetwork') -or $collected.Contains('SECRET_CONFIG')) { throw 'Log collection failed.' }
        if (-not $collected.Contains('没有此日志。')) { throw 'Missing log status not reported.' }
        if ((Get-Content -LiteralPath (Join-Path $testDirectory 'startup.log')).Count -ne 3) { throw 'Collection changed the log.' }
        Write-Output 'Collector self-test passed; only temporary fixtures were read.'
    } finally {
        # Remove only the explicit test files; never recursively delete a computed folder.
        Remove-Item -LiteralPath (Join-Path $testDirectory 'startup.log'), (Join-Path $testDirectory 'config.json')
        Remove-Item -LiteralPath $testDirectory
    }
    exit 0
}

$lines = New-Object 'System.Collections.Generic.List[string]'
$lines.Add('校园网启动日志（诊断版 1.0.1）')
$lines.Add('收集时间：' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz'))
try {
    $lastBoot = (Get-CimInstance Win32_OperatingSystem -Property LastBootUpTime -OperationTimeoutSec 5).LastBootUpTime
    $lines.Add('Windows 最近启动时间：' + $lastBoot.ToString('yyyy-MM-dd HH:mm:ss zzz'))
} catch { $lines.Add('Windows 最近启动时间：读取失败（不影响日志收集）') }
try {
    $exe = Join-Path $PSScriptRoot 'CampusLogin.exe'
    $lines.Add('当前文件夹程序版本：' + [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion)
    $runKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run')
    $registered = $null
    if ($null -ne $runKey) { try { $registered = $runKey.GetValue('CampusLogin') } finally { $runKey.Dispose() } }
    $expected = '"' + $exe + '" --startup'
    $lines.Add('自启项是否指向本文件夹程序：' + [string]::Equals($registered, $expected, [StringComparison]::OrdinalIgnoreCase))
} catch { $lines.Add('程序版本或自启路径检查失败：' + $_.Exception.GetType().Name) }
$lines.Add('当前校园网程序进程数：' + @(Get-Process -Name CampusLogin -ErrorAction SilentlyContinue).Count)
$logDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CampusLogin\logs'
foreach ($line in (Read-StartupLogs $logDirectory)) { $lines.Add($line) }
$lines.Add('本工具没有读取账号配置，没有解密密码，也没有修改启动项或执行登录。')
try {
    $reportPath = Join-Path $PSScriptRoot '启动诊断结果.txt'
    $lines | Set-Content -LiteralPath $reportPath -Encoding UTF8
    $lines | ForEach-Object { Write-Host $_ }
    Write-Host ('结果已保存到：' + $reportPath)
} catch {
    $lines | ForEach-Object { Write-Host $_ }
    Write-Host '此文件夹无法写入报告，请复制上面的文字。'
    exit 1
}
