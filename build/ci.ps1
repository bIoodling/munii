$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force out/ci | Out-Null
dotnet --info 2>&1 | Set-Content out/ci/dotnet-info.txt
