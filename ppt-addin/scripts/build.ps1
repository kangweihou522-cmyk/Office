$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project 'dist'
$package = Join-Path $out 'IconShapes-Windows'
New-Item -ItemType Directory -Force -Path $package | Out-Null

dotnet build (Join-Path $project 'src/IconShapes.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'The PowerPoint add-in build failed.' }
dotnet build (Join-Path $project 'setup/IconShapes.Setup.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'The installer build failed.' }
dotnet run --project (Join-Path $project 'tests/IconShapes.Tests.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'The library tests failed.' }

$files = @(
    (Join-Path $project 'src/bin/Release/net48/IconShapes.dll'),
    (Join-Path $project 'setup/bin/Release/net48/IconShapes.Setup.exe'),
    (Join-Path $project 'README.md'),
    (Join-Path $project 'categories.md'),
    (Join-Path $project 'starter/LUCIDE-LICENSE.txt'),
    (Join-Path $project 'science/SCIENCE-NOTICES.md'),
    (Join-Path $project 'science/MDI-LICENSE.txt'),
    (Join-Path $project 'science/OPENMOJI-LICENSE.txt')
)
Copy-Item -LiteralPath $files -Destination $package -Force
$archive = Join-Path $out 'IconShapes-Windows.zip'
Compress-Archive -LiteralPath @(
    (Join-Path $package 'IconShapes.dll'),
    (Join-Path $package 'IconShapes.Setup.exe'),
    (Join-Path $package 'README.md'),
    (Join-Path $package 'categories.md'),
    (Join-Path $package 'LUCIDE-LICENSE.txt'),
    (Join-Path $package 'SCIENCE-NOTICES.md'),
    (Join-Path $package 'MDI-LICENSE.txt'),
    (Join-Path $package 'OPENMOJI-LICENSE.txt')
) -DestinationPath $archive -Force
Get-FileHash -Algorithm SHA256 -LiteralPath $archive
