param([string]$Msi)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $root
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if (-not $Msi) { $Msi = Join-Path $root "artifacts\Battree-$version-win-x64-standalone.msi" }
$env:DOTNET_CLI_HOME = Join-Path $root '.buildhome'
$env:NUGET_PACKAGES = Join-Path $root '.packages'
$Msi = [IO.Path]::GetFullPath($Msi)
if (-not (Test-Path -LiteralPath $Msi)) { throw "Build the standalone MSI first: $Msi" }
$extension = Join-Path $root '.wix\extensions\WixToolset.BootstrapperApplications.wixext\6.0.2\wixext6\WixToolset.BootstrapperApplications.wixext.dll'
if (-not (Test-Path -LiteralPath $extension)) {
    & .tools\wix.exe extension add WixToolset.BootstrapperApplications.wixext/6.0.2
    if ($LASTEXITCODE -ne 0) { throw 'Could not restore the native bootstrapper extension.' }
}
$destination = Join-Path $root 'Installers'
New-Item -ItemType Directory -Force -Path $destination | Out-Null
$exe = Join-Path $destination 'Battree-Setup.exe'
& .tools\wix.exe build installer\Bundle.wxs -arch x64 -ext WixToolset.BootstrapperApplications.wixext -pdbtype none `
    -d "SourceRoot=$root" -d "MsiPath=$Msi" -d "AppVersion=$version" -o $exe
if ($LASTEXITCODE -ne 0) { throw 'Could not build the EXE installer.' }
Copy-Item -LiteralPath $Msi -Destination (Join-Path $destination 'Battree.msi') -Force
Get-FileHash -LiteralPath $exe,(Join-Path $destination 'Battree.msi') -Algorithm SHA256 | ForEach-Object {
    $_.Hash + '  ' + [IO.Path]::GetFileName($_.Path)
} | Set-Content -LiteralPath (Join-Path $destination 'SHA256SUMS.txt')
Write-Output "Installer ready: $exe"
