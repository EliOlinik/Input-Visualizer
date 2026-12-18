# Builds a self-contained single-file x64 release of the app into .\dist
# Usage:  .\publish.cmd   (or .\publish.ps1 where the execution policy allows it)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'dist'

dotnet publish (Join-Path $root 'src\InputVisualizer.App\InputVisualizer.App.csproj') `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None `
    -o $out
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

Write-Host "`nPublished to $out"
Get-ChildItem $out | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}} | Format-Table -AutoSize
Write-Host "Run $out\InputVisualizer.App.exe (no administrator rights needed)."
