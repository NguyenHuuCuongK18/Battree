param([string]$Msi)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if (-not $Msi) { $Msi = Join-Path $root "artifacts\Battree-$version-win-x64-standalone.msi" }
$Msi = [IO.Path]::GetFullPath($Msi)
$target = [IO.Path]::GetFullPath((Join-Path $root 'artifacts\installed-smoke'))
if (-not $target.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Test target must remain inside the workspace.' }
if (Test-Path -LiteralPath $target) { throw "Test target already exists: $target" }
if (Test-Path 'HKCU:\Software\Battree') { throw 'Battree is already installed for this user. Run the test in a clean test account.' }
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Get-ItemProperty -LiteralPath $runKey -Name Battree -ErrorAction SilentlyContinue) { throw 'A Battree startup entry already exists.' }
$app = $null
$installed = $false
function Invoke-Msi([string]$operation, [string]$log, [string]$extra = '') {
    $arguments = $operation + ' "' + $Msi + '" /qn /norestart /L*v "' + $log + '" ' + $extra
    $process = Start-Process msiexec.exe -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -notin @(0,3010)) { throw "Windows Installer returned $($process.ExitCode). See $log" }
}
try {
    Invoke-Msi '/i' (Join-Path $root 'artifacts\installer-install.log') ('INSTALLFOLDER="' + $target + '"')
    $installed = $true
    $executable = Join-Path $target 'Battree.exe'
    foreach ($file in @('Battree.exe','Helpers\headsetcontrol.exe','ThirdParty\HeadsetControl-LICENSE.txt','ThirdParty\headsetcontrol-4.3.0.tar.gz')) {
        if (-not (Test-Path -LiteralPath (Join-Path $target $file))) { throw "Missing installed file: $file" }
    }
    $env:BATTREE_DATA_DIR = Join-Path $root 'artifacts\installer-smoke-data'
    $report = Join-Path $root 'artifacts\installed-diagnostics.json'
    $probe = Start-Process -FilePath $executable -ArgumentList ('--diagnose "' + $report + '"') -WindowStyle Hidden -PassThru -Wait
    if ($probe.ExitCode -ne 0) { throw 'Installed executable diagnostics failed.' }
    $app = Start-Process -FilePath $executable -ArgumentList '--smoke-test 90' -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 3
    if ($app.HasExited) { throw 'Installed tray process exited unexpectedly.' }
    # Exercise removal of an optional startup entry while the tray process is running.
    New-ItemProperty -LiteralPath $runKey -Name Battree -PropertyType String -Value ('"' + $executable + '"') -Force | Out-Null
    Invoke-Msi '/x' (Join-Path $root 'artifacts\installer-uninstall.log')
    $installed = $false
    if (-not $app.WaitForExit(10000)) { throw 'Uninstaller did not close the tray process.' }
    if (Test-Path -LiteralPath $executable) { throw 'Executable remains after uninstall.' }
    if (Get-ItemProperty -LiteralPath $runKey -Name Battree -ErrorAction SilentlyContinue) { throw 'Startup entry remains after uninstall.' }
    if (Test-Path 'HKCU:\Software\Battree') {
        $properties = (Get-ItemProperty 'HKCU:\Software\Battree').PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' }
        if ($properties) { throw 'Battree installation registry values remain.' }
    }
    Write-Output 'PASS: install, bundled files, installed device scan, tray launch, running-process shutdown, startup cleanup, uninstall.'
} finally {
    if ($installed) { Invoke-Msi '/x' (Join-Path $root 'artifacts\installer-cleanup.log') }
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -ErrorAction SilentlyContinue }
}
