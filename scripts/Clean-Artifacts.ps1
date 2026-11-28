[CmdletBinding(SupportsShouldProcess)]
param([switch]$IncludeBuildOutputs)
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
$targets = @('artifacts', '.tools\cabcache')
if ($IncludeBuildOutputs) {
    foreach ($project in @('src\Battree','src\Battree.Core','tests\Battree.Tests')) {
        $targets += "$project\bin", "$project\obj"
    }
}
$removedBytes = [long]0
foreach ($relative in $targets) {
    $target = [IO.Path]::GetFullPath((Join-Path $workspace $relative))
    if (-not $target.StartsWith($workspace + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Unsafe cleanup path: $target" }
    if (-not (Test-Path -LiteralPath $target)) { continue }
    $items = @(Get-Item -LiteralPath $target) + @(Get-ChildItem -LiteralPath $target -Force -Recurse)
    if ($items | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }) { throw "Cleanup refuses junctions/symlinks: $target" }
    $bytes = ($items | Where-Object { -not $_.PSIsContainer } | Measure-Object Length -Sum).Sum
    if ($PSCmdlet.ShouldProcess($target, 'Remove generated build files')) {
        Remove-Item -LiteralPath $target -Recurse -Force
        $removedBytes += $bytes
    }
}
Write-Output ('Removed {0:N1} MiB. Installers, source, dependencies and downloaded build tools were retained.' -f ($removedBytes / 1MB))
