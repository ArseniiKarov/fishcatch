param(
    [string]$UnityEditor
)

$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$versionLine = Get-Content -LiteralPath (Join-Path $project 'ProjectSettings\ProjectVersion.txt') |
    Where-Object { $_ -match '^m_EditorVersion:\s+' } |
    Select-Object -First 1
if ($versionLine -notmatch '^m_EditorVersion:\s+(\S+)') {
    throw 'Could not read the required Unity version from ProjectVersion.txt.'
}
$version = $Matches[1]

if (-not $UnityEditor) {
    $UnityEditor = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Unity.exe"
}
if (-not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) {
    throw "Unity $version was not found at '$UnityEditor'. Install it with Unity Hub or supply -UnityEditor."
}
$UnityEditor = (Resolve-Path -LiteralPath $UnityEditor).Path

$buildRoot = Join-Path $project 'Builds'
$destination = Join-Path $buildRoot ('FishCatch-Windows-x64-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $destination | Out-Null
$exe = Join-Path $destination 'FishCatch.exe'
$log = "$destination.log"
$arguments = @(
    '-batchmode', '-nographics', '-quit',
    '-projectPath', ('"{0}"' -f $project),
    '-buildTarget', 'Win64',
    '-buildWindows64Player', ('"{0}"' -f $exe),
    '-logFile', ('"{0}"' -f $log)
)

Write-Host "Building FishCatch for Windows x64 with Unity $version..."
$process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -PassThru -Wait
if ($process.ExitCode -ne 0) {
    throw "Unity returned exit code $($process.ExitCode). See '$log'."
}
if (-not ((Test-Path -LiteralPath $exe -PathType Leaf) -and
          (Test-Path -LiteralPath (Join-Path $destination 'UnityPlayer.dll') -PathType Leaf) -and
          (Test-Path -LiteralPath (Join-Path $destination 'FishCatch_Data') -PathType Container))) {
    throw "Unity did not produce the complete Windows player. See '$log'."
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = "$destination.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory($destination, $archive)
Write-Host "Executable: $exe"
Write-Host "Complete Windows build: $archive"
