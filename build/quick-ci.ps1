$ErrorActionPreference = 'Stop'
$env:DOTNET_NOLOGO = 'true'
New-Item -ItemType Directory -Force out/ci | Out-Null
dotnet --info | Set-Content out/ci/dotnet-info.txt
if ($LASTEXITCODE) { throw 'SDK inspection failed' }
dotnet build tests/Smoke/Smoke.csproj -c Release
if ($LASTEXITCODE) { throw 'Windows build failed' }
$test = Start-Process -FilePath 'tests/Smoke/bin/Release/net10.0-windows/Smoke.exe' -WindowStyle Hidden -PassThru -RedirectStandardOutput out/ci/tests.txt -RedirectStandardError out/ci/errors.txt
if (!$test.WaitForExit(60000)) {
    $test.Kill()
    throw 'Smoke test timed out'
}
$test.WaitForExit()
Get-Content out/ci/tests.txt, out/ci/errors.txt
if ($test.ExitCode) { throw 'Windows UI tests failed' }
dotnet build src/Munii.Admin/Munii.Admin.csproj -c Release
if ($LASTEXITCODE) { throw 'Administration helper build failed' }
dotnet build src/Munii.ControllerRuntime/Munii.ControllerRuntime.csproj -c Release
if ($LASTEXITCODE) { throw 'Controller runtime build failed' }
