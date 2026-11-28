param([switch]$SkipTests, [switch]$FrameworkDependent)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $root
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
$env:DOTNET_CLI_HOME = Join-Path $root '.buildhome'
$env:NUGET_PACKAGES = Join-Path $root '.packages'
$env:DOTNET_NOLOGO = '1'
New-Item -ItemType Directory -Force .tools\downloads,artifacts | Out-Null

function Invoke-Checked([string]$program, [string[]]$arguments) {
    & $program @arguments
    if ($LASTEXITCODE -ne 0) { throw "$program exited with $LASTEXITCODE" }
}
function Get-PinnedFile([string]$url, [string]$file, [string]$hash) {
    if (-not (Test-Path -LiteralPath $file)) { Invoke-WebRequest -Uri $url -OutFile $file -UseBasicParsing }
    $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    if ($actual -ne $hash) { throw "Checksum mismatch for $file. Expected $hash, found $actual" }
}

$release = 'https://github.com/Sapd/HeadsetControl/releases/download/4.3.0'
Get-PinnedFile "$release/headsetcontrol-windows-x86_64.exe" '.tools\downloads\headsetcontrol.exe' 'E371DA043710DDB8FC70AF77F2CCAD1CD03F8C6F49BA423E08764AD7A94A3C40'
Get-PinnedFile "$release/headsetcontrol-4.3.0.tar.gz" '.tools\downloads\headsetcontrol-4.3.0.tar.gz' '918DCACF8AEF347744B36B2D259D76880FA64B3869F0F8EF26B6576B873D28A7'
Get-PinnedFile 'https://raw.githubusercontent.com/Sapd/HeadsetControl/4.3.0/license' '.tools\downloads\HeadsetControl-LICENSE.txt' 'F01E72BE1EC09516D50F7B728338EE92CFB3CC36D6EFA477CB2FBCBD040D70C5'
& (Join-Path $PSScriptRoot 'Generate-Icon.ps1')
if (-not $SkipTests) {
    Invoke-Checked 'dotnet' @('test','tests\Battree.Tests\Battree.Tests.csproj','-c','Release','--logger','trx;LogFileName=battery-tests.trx','--results-directory','artifacts\test-results')
}
$flavor = if ($FrameworkDependent) { 'framework-dependent' } else { 'standalone' }
$publish = Join-Path $root "artifacts\publish-$flavor"
$selfContained = if ($FrameworkDependent) { 'false' } else { 'true' }
Invoke-Checked 'dotnet' @('publish','src\Battree\Battree.csproj','-c','Release','-r','win-x64','--self-contained',$selfContained,
    '-o',$publish,'-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=false','-p:DebugType=None','-p:DebugSymbols=false')

$notices = Join-Path $publish 'ThirdParty'
Copy-Item -LiteralPath (Join-Path $env:NUGET_PACKAGES 'hidsharp\2.6.4\LICENSE.txt') -Destination (Join-Path $notices 'HidSharp-LICENSE.txt')
if (-not $FrameworkDependent) {
    $runtime = Get-ChildItem (Join-Path $env:NUGET_PACKAGES 'microsoft.netcore.app.runtime.win-x64') -Directory |
        Where-Object { $_.Name -like '10.*' } | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    Copy-Item -LiteralPath (Join-Path $runtime.FullName 'LICENSE.TXT') -Destination (Join-Path $notices 'DOTNET-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $runtime.FullName 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices 'DOTNET-THIRD-PARTY-NOTICES.txt')
} else {
    # Runtime isn't redistributed in the small variant; include links in the notice files.
    Set-Content -LiteralPath (Join-Path $notices 'DOTNET-LICENSE.txt') -Value 'Runtime installed separately: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT'
    Set-Content -LiteralPath (Join-Path $notices 'DOTNET-THIRD-PARTY-NOTICES.txt') -Value 'Runtime installed separately: https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT'
}
if (-not (Test-Path .tools\wix.exe)) { Invoke-Checked 'dotnet' @('tool','install','wix','--version','6.0.2','--tool-path','.tools') }
Invoke-Checked '.tools\wix.exe' @('extension','add','WixToolset.UI.wixext/6.0.2')
$msi = Join-Path $root "artifacts\Battree-$version-win-x64-$flavor.msi"
Invoke-Checked '.tools\wix.exe' @('build','installer\Battree.wxs','-arch','x64','-ext','WixToolset.UI.wixext','-cc','.tools\cabcache',
    '-d',"SourceRoot=$root",'-d',"PublishDir=$publish",'-d',"AppVersion=$version",'-o',$msi)
$zip = Join-Path $root "artifacts\Battree-$version-win-x64-$flavor.zip"
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $zip -Force
Get-FileHash -LiteralPath $msi,$zip -Algorithm SHA256 | ForEach-Object {
    $_.Hash + '  ' + [IO.Path]::GetFileName($_.Path)
} | Set-Content -LiteralPath (Join-Path $root "artifacts\SHA256SUMS-$flavor.txt")
Write-Output "Built $msi and $zip"
if (-not $FrameworkDependent) { & (Join-Path $PSScriptRoot 'Build-Setup.ps1') -Msi $msi }
if (-not $FrameworkDependent) {
    Copy-Item -LiteralPath $zip -Destination (Join-Path $root 'Installers\Battree-Portable.zip') -Force
    Get-FileHash -LiteralPath (Join-Path $root 'Installers\Battree-Setup.exe'),(Join-Path $root 'Installers\Battree.msi'),(Join-Path $root 'Installers\Battree-Portable.zip') -Algorithm SHA256 | ForEach-Object {
        $_.Hash + '  ' + [IO.Path]::GetFileName($_.Path)
    } | Set-Content -LiteralPath (Join-Path $root 'Installers\SHA256SUMS.txt')
    $previewPath = Join-Path $root 'Installers\Preview.png'
    $preview = Start-Process -FilePath (Join-Path $publish 'Battree.exe') -ArgumentList ('--preview-icons "' + $previewPath + '"') -WindowStyle Hidden -PassThru -Wait
    if ($preview.ExitCode -ne 0) { throw 'Indicator preview rendering failed.' }
}
