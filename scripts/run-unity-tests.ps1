param(
    [ValidateSet('EditMode', 'PlayMode', 'All')]
    [string]$Platform = 'All',
    [string]$UnityPath = '',
    [string]$TestFilter = '',
    [string]$ResultsDir = 'Logs/TestResults',
    [switch]$WithGraphics
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot

# Auto-detect Unity Editor executable from ProjectVersion.txt if not provided
if ([string]::IsNullOrWhiteSpace($UnityPath)) {
    $unityVersion = '2022.3.62f3'
    $versionFile = Join-Path $repoRoot 'ProjectSettings\ProjectVersion.txt'
    if (Test-Path $versionFile) {
        $match = Select-String -Path $versionFile -Pattern '^m_EditorVersion:\s*(\S+)'
        if ($match) {
            $unityVersion = $match.Matches[0].Groups[1].Value
        }
    }

    $UnityPath = "C:\Program Files\Unity\Hub\Editor\$unityVersion\Editor\Unity.exe"
}

if (-not (Test-Path $UnityPath)) {
    Write-Error "Unity executable not found at: $UnityPath"
    exit 1
}

# Fail fast if Unity Editor UI holds the project lock
$runningUnity = Get-Process Unity -ErrorAction SilentlyContinue
if ($runningUnity) {
    Write-Error "Unity Editor is currently open; close it before running headless CLI tests."
    exit 2
}

$absResults = if ([System.IO.Path]::IsPathRooted($ResultsDir)) {
    $ResultsDir
} else {
    Join-Path $repoRoot $ResultsDir
}
New-Item -ItemType Directory -Force -Path $absResults | Out-Null

function Invoke-UnityTestSuite {
    param([string]$Mode)

    $xmlPath = Join-Path $absResults "$Mode-results.xml"
    $logPath = Join-Path $absResults "$Mode-unity.log"

    if (Test-Path $xmlPath) { Remove-Item $xmlPath -Force }
    if (Test-Path $logPath) { Remove-Item $logPath -Force }

    $gfxArg = if ($WithGraphics) { '' } else { '-nographics ' }
    $argString = "-batchmode ${gfxArg}-runTests -testPlatform $Mode -projectPath `"$repoRoot`" -testResults `"$xmlPath`" -logFile `"$logPath`""
    if (-not [string]::IsNullOrWhiteSpace($TestFilter)) {
        $argString += " -testFilter `"$TestFilter`""
    }

    Write-Host "[$Mode] Running Unity CLI tests..." -ForegroundColor Cyan

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $UnityPath
    $psi.Arguments = $argString
    $psi.UseShellExecute = $false

    $proc = [System.Diagnostics.Process]::Start($psi)
    $proc.WaitForExit()
    $exitCode = $proc.ExitCode

    if (-not (Test-Path $xmlPath)) {
        Write-Host "[$Mode] Results XML missing (ExitCode: $exitCode). Checking log: $logPath" -ForegroundColor Red
        if (Test-Path $logPath) {
            Select-String -Path $logPath -Pattern 'error CS|Compilation failed|Scripts have compiler errors|Aborting batchmode|No valid Unity Editor license' |
                ForEach-Object { Write-Host $_.Line -ForegroundColor Red }
        }
        return $false
    }

    [xml]$xml = Get-Content -Path $xmlPath -Raw
    $run = $xml.'test-run'
    $total = [int]$run.total
    $passed = [int]$run.passed
    $failed = [int]$run.failed
    $skipped = [int]$run.skipped
    $duration = $run.duration

    $color = if ($failed -eq 0 -and $total -gt 0 -and $exitCode -eq 0) { 'Green' } else { 'Red' }
    Write-Host "[$Mode] Total: $total | Passed: $passed | Failed: $failed | Skipped: $skipped | Duration: ${duration}s | ExitCode: $exitCode" -ForegroundColor $color

    # Surface any [LIVE STRESS] telemetry lines emitted by tests
    $outputNodes = $xml.SelectNodes('//test-case/output')
    foreach ($outNode in $outputNodes) {
        if (-not $outNode -or [string]::IsNullOrWhiteSpace($outNode.InnerText)) { continue }
        $lines = $outNode.InnerText -split "`r?`n"
        foreach ($line in $lines) {
            if ($line -match '\[LIVE STRESS\]') {
                Write-Host "  $line" -ForegroundColor Yellow
            }
        }
    }

    if ($failed -gt 0) {
        $failedNodes = $xml.SelectNodes('//test-case[@result="Failed"]')
        foreach ($node in $failedNodes) {
            Write-Host "  FAIL: $($node.fullname)" -ForegroundColor Red
            if ($node.failure -and $node.failure.message) {
                Write-Host "    Message: $($node.failure.message.InnerText.Trim())" -ForegroundColor DarkRed
            }
            if ($node.failure -and $node.failure.'stack-trace') {
                $traceLines = ($node.failure.'stack-trace'.InnerText.Trim() -split "`r?`n") | Select-Object -First 8
                foreach ($line in $traceLines) {
                    Write-Host "    $line" -ForegroundColor DarkGray
                }
            }
        }
    }

    return ($failed -eq 0 -and $total -gt 0 -and $exitCode -eq 0)
}

$modes = if ($Platform -eq 'All') { @('EditMode', 'PlayMode') } else { @($Platform) }
$allPassed = $true

foreach ($mode in $modes) {
    $ok = Invoke-UnityTestSuite -Mode $mode
    if (-not $ok) {
        $allPassed = $false
    }
}

if ($allPassed) {
    Write-Host "All requested Unity test suites PASSED." -ForegroundColor Green
    exit 0
} else {
    Write-Host "One or more Unity test suites FAILED." -ForegroundColor Red
    exit 1
}
