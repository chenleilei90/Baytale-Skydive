param([string]$Python = "$PSScriptRoot\..\..\..\.venv\Scripts\python.exe", [switch]$LocalAI)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$output = Join-Path $PSScriptRoot "build\portable-$stamp"
$work = Join-Path $output 'work'
$folder = Join-Path $output 'Baytale Skydive'
$archive = Join-Path $output 'Baytale-Skydive-win-x64.zip'
if (Test-Path -LiteralPath $output) { throw 'Output folder already exists' }
New-Item -ItemType Directory -Path $folder,$work | Out-Null

& $Python -m PyInstaller --noupx --name SkydiveModel --distpath $folder --workpath $work --specpath $work --paths "$root\src" --exclude-module pytest --exclude-module _pytest --exclude-module PIL --exclude-module pygments "$PSScriptRoot\bridge.py"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& "$PSScriptRoot\build.ps1" -OutputDir $folder
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Copy-Item -LiteralPath "$root\LICENSE", "$PSScriptRoot\README.md" -Destination $folder
& $Python "$PSScriptRoot\notices.py" "$folder\Licenses"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($LocalAI) { & "$PSScriptRoot\prepare-local.ps1" -Destination "$folder\LocalAI" }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($folder, $archive, [IO.Compression.CompressionLevel]::Fastest, $true)
Get-FileHash -LiteralPath $archive -Algorithm SHA256 | Format-List
