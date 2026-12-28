param(
    [string]$TelemetryDir = 'Logs/Telemetry',
    [string]$Scene = '',
    [int]$Last = 20
)

$repoRoot = Split-Path -Parent $PSScriptRoot
$absDir = if ([System.IO.Path]::IsPathRooted($TelemetryDir)) {
    $TelemetryDir
} else {
    Join-Path $repoRoot $TelemetryDir
}

if (-not (Test-Path $absDir)) {
    Write-Host "Telemetry directory not found: $absDir" -ForegroundColor Yellow
    exit 0
}

$files = Get-ChildItem -Path $absDir -Filter '*.jsonl' -File |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First $Last

if (-not $files) {
    Write-Host "No .jsonl telemetry files found in: $absDir" -ForegroundColor Yellow
    exit 0
}

$rows = New-Object System.Collections.ArrayList

foreach ($file in $files) {
    $summaryLine = Get-Content -Path $file.FullName |
        Where-Object { $_ -match '"type"\s*:\s*"summary"' } |
        Select-Object -Last 1

    if (-not $summaryLine) { continue }

    $s = $summaryLine | ConvertFrom-Json
    if (-not [string]::IsNullOrWhiteSpace($Scene) -and $s.sceneName -ne $Scene) { continue }
    [void]$rows.Add([PSCustomObject]@{
        File         = $file.Name
        Controller   = $s.controllerId
        Scene        = $s.sceneName
        Survived     = $s.survived
        DurationS    = [math]::Round([double]$s.durationSeconds, 2)
        Kills        = [int]$s.totalKills
        StaggerPct   = [math]::Round([double]$s.staggerKillRatio * 100.0, 1)
        AvgFocus     = [math]::Round([double]$s.avgFocus, 1)
        OverdrivePct = [math]::Round([double]$s.overdriveUptimeRatio * 100.0, 1)
        DistM        = [math]::Round([double]$s.distanceTraveled, 1)
        StuckS       = [math]::Round([double]$s.stuckSeconds, 2)
        Violations   = [int]$s.watchdogViolations
    })
}

if ($rows.Count -eq 0) {
    Write-Host "No completed run summaries found in $absDir" -ForegroundColor Yellow
    exit 0
}

Write-Host "`n=== Telemetry Run Summaries ($($rows.Count) runs) ===" -ForegroundColor Cyan
$rows | Format-Table -AutoSize

$groups = $rows | Group-Object Controller
if ($groups.Count -gt 0) {
    Write-Host "=== Averages by Controller ===" -ForegroundColor Cyan
    $avgRows = foreach ($g in $groups) {
        [PSCustomObject]@{
            Controller   = $g.Name
            Runs         = $g.Count
            SurvivalPct  = [math]::Round((@($g.Group | Where-Object { $_.Survived }).Count / $g.Count) * 100.0, 1)
            AvgDurationS = [math]::Round(($g.Group | Measure-Object DurationS -Average).Average, 2)
            AvgKills     = [math]::Round(($g.Group | Measure-Object Kills -Average).Average, 2)
            AvgStaggerP  = [math]::Round(($g.Group | Measure-Object StaggerPct -Average).Average, 1)
            AvgFocus     = [math]::Round(($g.Group | Measure-Object AvgFocus -Average).Average, 1)
            AvgDistM     = [math]::Round(($g.Group | Measure-Object DistM -Average).Average, 1)
            AvgStuckS    = [math]::Round(($g.Group | Measure-Object StuckS -Average).Average, 2)
            TotalViol    = ($g.Group | Measure-Object Violations -Sum).Sum
        }
    }
    $avgRows | Format-Table -AutoSize
}
