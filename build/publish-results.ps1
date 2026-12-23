# Copies CI logs and screenshots to the orphan branch "ci-results" so they can be
# inspected with plain git. The branch is overwritten on every run.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:RUNNER_TEMP 'ci-results'
New-Item -ItemType Directory -Force $dir | Out-Null
if (Test-Path out/ci) { Copy-Item out/ci/* $dir -Recurse -Force }
"commit: $env:GITHUB_SHA`nref: $env:GITHUB_REF`nrun: $env:GITHUB_RUN_ID`nfinished: $(Get-Date -Format o)" | Set-Content (Join-Path $dir 'RUN.txt')
Push-Location $dir
git init -q
git checkout -q -b ci-results
git config user.name 'github-actions'
git config user.email 'github-actions@users.noreply.github.com'
git add -A
git commit -qm "CI results for $env:GITHUB_SHA"
git push -q -f "https://x-access-token:$($env:GH_TOKEN)@github.com/$env:GITHUB_REPOSITORY.git" ci-results
Pop-Location
