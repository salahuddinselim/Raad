# Builds Raad and its installer: tests, self-contained publish, then Inno Setup.
# Output: dist\RaadSetup-<version>.exe
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet test Raad.sln -c Release
dotnet publish src\Raad\Raad.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o publish

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 not found. Install it: winget install JRSoftware.InnoSetup' }

# Antivirus can lock files in the output folder while Inno stamps the icon, so build in temp and copy.
$tmp = Join-Path $env:TEMP 'raad-inno'
New-Item -ItemType Directory -Force $tmp, dist | Out-Null
& $iscc "/O$tmp" installer\Raad.iss
Copy-Item "$tmp\RaadSetup-*.exe" dist\ -Force
Get-ChildItem dist
