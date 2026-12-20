param([switch]$Tests, [string]$OutputDir = "$PSScriptRoot\build")

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$libs = @('WindowsBase', 'PresentationCore', 'PresentationFramework', 'System.Speech', 'UIAutomationClient', 'UIAutomationTypes') |
    ForEach-Object { '/reference:' + (Join-Path $framework "WPF\$_.dll") }
$libs += @('System.Xaml', 'System.Windows.Forms', 'System.Drawing', 'System.Web.Extensions', 'System.Net.Http') |
    ForEach-Object { '/reference:' + (Join-Path $framework "$_.dll") }
if (!(Test-Path -LiteralPath $OutputDir)) { New-Item -ItemType Directory -Path $OutputDir | Out-Null }
$flags = @('/nologo','/langversion:5','/platform:x64','/warnaserror+','/optimize+','/codepage:65001')
$files = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File
$flags += "/resource:$PSScriptRoot\Panel.xaml,Panel.xaml", "/win32icon:$PSScriptRoot\BaytaleSkydive.ico"
if ($Tests) {
    $testExe = Join-Path $OutputDir 'DesktopTests.exe'
    & $compiler @flags @libs /target:exe /main:Skydive.Tests "/out:$testExe" $files.FullName
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    & $testExe
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
$exe = Join-Path $OutputDir 'Baytale Skydive.exe'
$source = ($files | Where-Object { $_.Name -notlike '*Tests.cs' }).FullName
& $compiler @flags @libs /target:winexe /main:Skydive.Desktop "/out:$exe" $source
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Write-Output $exe
