# Builds the app, installs it for the current user, adds a Start Menu shortcut, and starts it.
# Needs the .NET 10 SDK. Run:  powershell -ExecutionPolicy Bypass -File install.ps1
$ErrorActionPreference = 'Stop'

$name = 'win-util-switchboard'
$dest = Join-Path $env:LOCALAPPDATA "Programs\$name"
$exe = Join-Path $dest "$name.exe"
$project = Join-Path $PSScriptRoot 'src\WinUtilSwitchboard'

# Build first. If the build fails, nothing on this PC has been stopped or replaced.
dotnet build $project -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Build failed. Nothing was changed." }

# Stop a running copy from this install folder, and wait until it has let go of its files.
# Asked politely first (version 0.2 and later), so a recording in progress is finished properly and the tray icon goes.
$running = @(Get-Process $name -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
if ($running) { & $exe --quit | Out-Null; $running | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue }
$running | Where-Object { -not $_.HasExited } | Stop-Process
$running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue

dotnet publish $project -c Release -o $dest --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Publish failed. The app is stopped; fix the error and run this again." }

$link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Switchboard.lnk'))
$link.TargetPath = $exe
$link.Save()

Start-Process $exe
"Installed version $((& $exe --version | Out-String).Trim()) to $dest and started it. It is in the Start Menu as 'Switchboard'."
