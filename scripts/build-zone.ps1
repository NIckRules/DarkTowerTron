param(
    [string]$Blueprint = 'Assets/Data/Blueprints/BP_Arena_Demo.json',
    [switch]$WithGraphics,
    [switch]$RebuildTemplate,
    [string]$UnityPath = ''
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
    Write-Error "Unity Editor is currently open; close it before running headless CLI zone build."
    exit 2
}

$logDir = Join-Path $repoRoot 'Logs\Blueprints'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$logPath = Join-Path $logDir 'build-zone.log'
if (Test-Path $logPath) { Remove-Item $logPath -Force }

$gfxArg = if ($WithGraphics) { '' } else { '-nographics ' }
$previewArg = if ($WithGraphics) { ' -renderPreview' } else { '' }
$templateArg = if ($RebuildTemplate) { ' -rebuildTemplate' } else { '' }
$argString = "-batchmode ${gfxArg}-projectPath `"$repoRoot`" -executeMethod DarkTowerTron.Gameplay.Editor.ZoneBuilder.BuildFromCLI -blueprint `"$Blueprint`"$previewArg$templateArg -logFile `"$logPath`""

Write-Host "[ZoneBuilder] Building '$Blueprint' (WithGraphics=$WithGraphics)..." -ForegroundColor Cyan

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $UnityPath
$psi.Arguments = $argString
$psi.UseShellExecute = $false

$proc = [System.Diagnostics.Process]::Start($psi)
$proc.WaitForExit()
$exitCode = $proc.ExitCode

if (Test-Path $logPath) {
    Select-String -Path $logPath -Pattern '\[ZoneBuilder\]|\[Zone\]|error CS|Compilation failed|Aborting batchmode' |
        ForEach-Object { Write-Host $_.Line }
}

if ($exitCode -eq 0) {
    Write-Host "[ZoneBuilder] Build PASSED (ExitCode: 0)." -ForegroundColor Green
    exit 0
} else {
    Write-Host "[ZoneBuilder] Build FAILED (ExitCode: $exitCode). See $logPath" -ForegroundColor Red
    exit $exitCode
}
