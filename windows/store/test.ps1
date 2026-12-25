# CI only: signs a test package with a throwaway certificate, installs it and runs the self-test inside it.
$ErrorActionPreference = "Stop"
./windows/store/pack.ps1 -Out RibbitTest.msix
$cert = New-SelfSignedCertificate -Type Custom -Subject "CN=RibbitTest" -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My `
    -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
Export-Certificate -Cert $cert -FilePath test.cer | Out-Null
Import-Certificate -FilePath test.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
$signtool = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/*/x64/signtool.exe" | Sort-Object FullName | Select-Object -Last 1
& $signtool.FullName sign /fd SHA256 /sha1 $cert.Thumbprint RibbitTest.msix
if ($LASTEXITCODE) { throw "signing failed" }
Add-AppxPackage RibbitTest.msix
$package = Get-AppxPackage LoveChef.RibbitTest
if (-not $package) { throw "not installed" }

$mock = Start-Process python -ArgumentList tests/mock.py -PassThru
Start-Sleep 2
$test = Start-Process "$env:LOCALAPPDATA\Microsoft\WindowsApps\ribbit.exe" -ArgumentList "--selftest", "$pwd\selftest-msix" -PassThru
$null = $test.Handle
if (-not $test.WaitForExit(180000)) { $test.Kill(); Write-Host "timed out" }
Stop-Process -Id $mock.Id
Get-Content selftest-msix/selftest.log
Remove-AppxPackage $package.PackageFullName
if (Select-String -Path selftest-msix/selftest.log -Pattern '^FAIL' -Quiet) { exit 1 }
exit $test.ExitCode
