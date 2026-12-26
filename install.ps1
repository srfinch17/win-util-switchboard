# For people building from source. Everyone else: download the release and open it.
# Builds the one-file app, lets it install itself for the current user (Start Menu shortcut included), and starts it.
# Needs the .NET 10 SDK. Run:  powershell -ExecutionPolicy Bypass -File install.ps1
#   -Out <folder>   only build the one-file app into that folder (this is how a release is made); nothing is installed.
param([string]$Out)
$ErrorActionPreference = 'Stop'

$name = 'win-util-switchboard'
$project = Join-Path $PSScriptRoot 'src\WinUtilSwitchboard'
$build = if ($Out) { $Out } else { Join-Path ([IO.Path]::GetTempPath()) "$name-build-$([Guid]::NewGuid().ToString('N').Substring(0, 8))" }

# One file with .NET inside it, so the PC it lands on needs nothing installed first.
# RestoreLockedMode is off for this one build: naming the kind of PC adds entries the lock file does not hold.
# The packages are still the pinned versions.
dotnet publish $project -c Release -r win-x64 --self-contained true -o $build --nologo -v q `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:RestoreLockedMode=false -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw "Build failed. Nothing on this PC was changed." }
git -C $PSScriptRoot checkout -- src/WinUtilSwitchboard/packages.lock.json 2>$null   # the lock file as it was

$exe = Join-Path $build "$name.exe"
if ($Out) { "Built $exe ($([math]::Round((Get-Item $exe).Length / 1MB, 1)) MB)."; return }

# The app closes a running copy itself (asking it first, so a recording ends properly), then copies itself into place.
& $exe --install | Out-String | Write-Host
if ($LASTEXITCODE -ne 0) { throw "Install failed." }
Start-Process (Join-Path $env:LOCALAPPDATA "Programs\$name\$name.exe")
