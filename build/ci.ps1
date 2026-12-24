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
dotnet publish src/Munii/Munii.csproj -c Release -r win-x64 --self-contained true -o out/app
if ($LASTEXITCODE) { throw 'Publish failed' }
dotnet publish src/Munii.Admin/Munii.Admin.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o out/app/admin
if ($LASTEXITCODE) { throw 'Administration helper publish failed' }
dotnet publish src/Munii.ControllerRuntime/Munii.ControllerRuntime.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o out/app/controller
if ($LASTEXITCODE) { throw 'Controller runtime publish failed' }
Copy-Item LICENSE, THIRD_PARTY_NOTICES.md out/app
$dnsTest = Start-Process 'tests/Smoke/bin/Release/net10.0-windows/Smoke.exe' -ArgumentList '--native-dns', (Join-Path $PWD 'out/app/admin/munii-admin.exe') -WindowStyle Hidden -PassThru -RedirectStandardOutput out/ci/dns-tests.txt -RedirectStandardError out/ci/dns-errors.txt
if (!$dnsTest.WaitForExit(90000)) {
    $dnsTest.Kill()
    throw 'Native DNS helper test timed out'
}
$dnsTest.WaitForExit()
Get-Content out/ci/dns-tests.txt, out/ci/dns-errors.txt
if ($dnsTest.ExitCode) { throw 'Native DNS helper test failed' }
$displayTest = Start-Process 'tests/Smoke/bin/Release/net10.0-windows/Smoke.exe' -ArgumentList '--native-display', (Join-Path $PWD 'out/app/munii.exe') -WindowStyle Hidden -PassThru -RedirectStandardOutput out/ci/display-tests.txt -RedirectStandardError out/ci/display-errors.txt
if (!$displayTest.WaitForExit(90000)) {
    $displayTest.Kill()
    throw 'Native display test timed out'
}
$displayTest.WaitForExit()
Get-Content out/ci/display-tests.txt, out/ci/display-errors.txt
if ($displayTest.ExitCode) { throw 'Native display test failed' }


$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (!(Test-Path $compiler)) { throw 'Inno Setup compiler unavailable' }
& $compiler build/munii.iss
if ($LASTEXITCODE) { throw 'Installer compilation failed' }
$installRoot = Join-Path $env:RUNNER_TEMP 'munii-install-test'
$setup = Start-Process 'out/release/munii-setup.exe' -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$installRoot`"" -Wait -PassThru
if ($setup.ExitCode -or !(Test-Path (Join-Path $installRoot 'munii.exe'))) { throw 'Installer test failed' }
$installed = Start-Process (Join-Path $installRoot 'munii.exe') -PassThru
try {
    Start-Sleep -Seconds 5
    if ($installed.HasExited) { throw 'Installed application exited unexpectedly' }
} finally {
    if (!$installed.HasExited) { [void]$installed.CloseMainWindow(); if (!$installed.WaitForExit(10000)) { $installed.Kill() } }
}
$uninstall = Start-Process (Join-Path $installRoot 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
if ($uninstall.ExitCode -or (Test-Path (Join-Path $installRoot 'munii.exe'))) { throw 'Uninstall test failed' }
'Passed standalone installer, application launch and uninstall' | Add-Content out/ci/tests.txt
Compress-Archive -Path 'out/app/*' -DestinationPath 'out/release/munii-portable-x64.zip' -CompressionLevel Optimal -Force
$portableRoot = Join-Path $env:RUNNER_TEMP 'munii-portable-test'
Expand-Archive 'out/release/munii-portable-x64.zip' $portableRoot
$portable = Start-Process (Join-Path $portableRoot 'munii.exe') -PassThru
try {
    Start-Sleep -Seconds 5
    if ($portable.HasExited) { throw 'Portable application exited unexpectedly' }
} finally {
    if (!$portable.HasExited) { [void]$portable.CloseMainWindow(); if (!$portable.WaitForExit(10000)) { $portable.Kill() } }
}
'Passed portable archive launch' | Add-Content out/ci/tests.txt
Get-ChildItem out/release -File | Where-Object { $_.Extension -in '.exe', '.zip' } | Sort-Object Name | ForEach-Object {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
} | Set-Content out/release/SHA256SUMS.txt -Encoding ascii

