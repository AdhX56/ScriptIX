<#
.SYNOPSIS
  Builds the ScriptIX Windows release files.

.DESCRIPTION
  Produces, in the "out" folder:
    ScriptIX-<version>-setup-win-x64.exe     installer (needs Inno Setup 6)
    ScriptIX-<version>-portable-win-x64.zip  portable edition, no installation
    scriptix-cli-<version>-<os>-<arch>.tar.gz command-line tool for Linux and macOS (x64, arm64)
    SHA256SUMS.txt                           checksums of all of them
  Every edition is self-contained: the target computer does not need the .NET runtime.

.PARAMETER SkipInstaller
  Build only the portable edition (use this when Inno Setup is not installed).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\build-release.ps1
#>
param([switch]$SkipInstaller)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

[xml]$proj = Get-Content 'src\ScriptIX.App\ScriptIX.App.csproj'
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in src\ScriptIX.App\ScriptIX.App.csproj' }
Write-Host "ScriptIX $version"

$out = Join-Path $root 'out'
$portable = Join-Path $out 'portable'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $portable | Out-Null

$publish = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
             '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
             '-p:EnableCompressionInSingleFile=true', '-p:DebugType=none', '-o', $portable)
Write-Host '[1/4] Publishing ScriptIX.exe'
dotnet publish 'src\ScriptIX.App\ScriptIX.App.csproj' @publish
if ($LASTEXITCODE) { throw 'dotnet publish failed (app)' }
Write-Host '[2/4] Publishing scriptix-cli.exe'
dotnet publish 'src\ScriptIX.Cli\ScriptIX.Cli.csproj' @publish
if ($LASTEXITCODE) { throw 'dotnet publish failed (cli)' }

Write-Host '[3/4] Portable zip'
$zipDir = Join-Path $out "ScriptIX-$version-portable-win-x64"
New-Item -ItemType Directory $zipDir | Out-Null
Copy-Item "$portable\ScriptIX.exe", "$portable\scriptix-cli.exe" $zipDir
Copy-Item 'installer\portable.txt' $zipDir
Copy-Item 'LICENSE' (Join-Path $zipDir 'LICENSE.txt')
Copy-Item 'NOTICE' (Join-Path $zipDir 'NOTICE.txt')
Copy-Item 'docs\guide.html' $zipDir
New-Item -ItemType Directory (Join-Path $zipDir 'samples') | Out-Null
Copy-Item 'samples\*' (Join-Path $zipDir 'samples')
Compress-Archive -Path $zipDir -DestinationPath "$zipDir.zip"

Write-Host '[3b] scriptix-cli for Linux and macOS'
foreach ($rid in 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64') {
  $name = "scriptix-cli-$version-$rid"
  $dir = Join-Path $out $name
  $cliPublish = @('-c', 'Release', '-r', $rid, '--self-contained', 'true', '-p:PublishSingleFile=true',
                  '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true',
                  '-p:DebugType=none', '-o', $dir)
  dotnet publish 'src\ScriptIX.Cli\ScriptIX.Cli.csproj' @cliPublish
  if ($LASTEXITCODE) { throw "dotnet publish failed (cli, $rid)" }
  Copy-Item 'LICENSE', 'NOTICE' $dir
  python tools\make_tarball.py $dir (Join-Path $out "$name.tar.gz") scriptix-cli
  if ($LASTEXITCODE) { throw "packing $name failed" }
  Remove-Item $dir -Recurse -Force
}

if ($SkipInstaller) {
  Write-Host '[4/4] Installer skipped (-SkipInstaller)'
} else {
  Write-Host '[4/4] Installer'
  $iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
  if (-not $iscc) { throw 'Inno Setup 6 was not found. Install it (winget install JRSoftware.InnoSetup) or use -SkipInstaller.' }
  & $iscc /Q "/DAppVersion=$version" "/DSourceDir=$portable" "/DOutputDir=$out" 'installer\ScriptIX.iss'
  if ($LASTEXITCODE) { throw 'Inno Setup failed' }
}

$files = Get-ChildItem $out -File | Where-Object { $_.Extension -in '.exe', '.zip', '.gz' }
$files | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name } |
  Set-Content (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
Write-Host ''
Write-Host 'Done. Release files:'
Get-ChildItem $out -File | ForEach-Object { '  {0,-48} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
