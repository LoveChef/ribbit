# Builds Ribbit.msix for the Microsoft Store (the Store signs it). Windows SDK required.
# Without the Partner Center identity values it builds a test package only.
param([string]$Name, [string]$Publisher, [string]$PublisherName, [string]$Out = "Ribbit.msix")
$ErrorActionPreference = "Stop"
if (-not $Name) { $Name = "LoveChef.RibbitTest" }
if (-not $Publisher) { $Publisher = "CN=RibbitTest" }
if (-not $PublisherName) { $PublisherName = "LoveChef" }

$root = Split-Path (Split-Path $PSScriptRoot)
$layout = Join-Path $root "msix-layout"
Remove-Item $layout -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish "$root/windows/Ribbit.csproj" -c Release -r win-x64 --self-contained -p:DebugType=none -o $layout
if ($LASTEXITCODE) { throw "publish failed" }
Copy-Item "$PSScriptRoot/Assets" $layout -Recurse

# The Store rejects a major version of 0, so app 0.x.y is packaged as 1.x.y.0.
$v = [version]([xml](Get-Content "$root/windows/Ribbit.csproj")).Project.PropertyGroup.Version
$version = "$([Math]::Max($v.Major, 1)).$($v.Minor).$($v.Build).0"
$manifest = Get-Content "$PSScriptRoot/AppxManifest.xml" -Raw -Encoding utf8
foreach ($pair in @{ Name = $Name; Publisher = $Publisher; PublisherName = $PublisherName; Version = $version }.GetEnumerator()) {
    $manifest = $manifest.Replace("{$($pair.Key)}", [Security.SecurityElement]::Escape($pair.Value))
}
Set-Content "$layout/AppxManifest.xml" $manifest -Encoding utf8

$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/makeappx.exe" | Sort-Object FullName | Select-Object -Last 1
& $makeappx.FullName pack /o /d $layout /p $Out
if ($LASTEXITCODE) { throw "makeappx failed" }
