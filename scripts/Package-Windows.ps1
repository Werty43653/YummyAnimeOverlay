[CmdletBinding()]
param(
    [string]$WindowsSdkVersion = '10.0.22621.0'
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$output = Join-Path $projectRoot 'artifacts\package'
New-Item -ItemType Directory -Path $output -Force | Out-Null

# A personal test certificate is created on this runner only. Its private key
# is not exported, committed or uploaded with the downloadable package.
$certificate = New-SelfSignedCertificate `
    -Type Custom `
    -Subject 'CN=YummyGameBar' `
    -FriendlyName 'YummyGameBar local test build' `
    -CertStoreLocation 'Cert:\CurrentUser\My' `
    -KeyAlgorithm RSA -KeyLength 2048 -HashAlgorithm SHA256 `
    -KeyUsage DigitalSignature -KeyExportPolicy NonExportable `
    -NotAfter (Get-Date).AddYears(1) `
    -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')

try {
    $solution = Join-Path $projectRoot 'YummyGameBar.sln'
    $arguments = @(
        $solution,
        '/restore', '/t:Build', '/m', '/v:minimal',
        '/p:Configuration=Release', '/p:Platform=x64',
        "/p:TargetPlatformVersion=$WindowsSdkVersion",
        '/p:GenerateAppxPackageOnBuild=true',
        '/p:UapAppxPackageBuildMode=SideloadOnly',
        '/p:AppxBundle=Never',
        "/p:AppxPackageDir=$output\",
        '/p:AppxPackageSigningEnabled=true',
        "/p:PackageCertificateThumbprint=$($certificate.Thumbprint)"
    )
    & MSBuild.exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "MSBuild failed with exit code $LASTEXITCODE" }

    $packages = @(Get-ChildItem $output -Recurse -File | Where-Object {
        $_.Extension -in '.appx', '.msix', '.appxbundle', '.msixbundle' -and
        $_.Name -like 'YummyGameBar_*' -and $_.FullName -notmatch '[\\/]Dependencies[\\/]'
    })
    if ($packages.Count -eq 0) { throw 'Build produced no YummyGameBar installable package.' }
    foreach ($package in $packages) {
        $publicCertificates = @(Get-ChildItem $package.DirectoryName -File -Filter '*.cer')
        if ($publicCertificates.Count -eq 0) {
            Export-Certificate -Cert $certificate -FilePath (Join-Path $package.DirectoryName 'YummyGameBar.cer') | Out-Null
        }
        $publicCertificates = @(Get-ChildItem $package.DirectoryName -File -Filter '*.cer')
        if ($publicCertificates.Count -ne 1) { throw 'The installer requires exactly one public signing certificate.' }
        $publicCertificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($publicCertificates[0].FullName)
        if ($publicCertificate.Thumbprint -ne $certificate.Thumbprint) { throw 'Public certificate does not match the package signing certificate.' }
    }
    $installer = @(Get-ChildItem $output -Recurse -File -Filter 'Add-AppDevPackage.ps1')
    if ($installer.Count -eq 0) { throw 'The SDK did not generate Add-AppDevPackage.ps1.' }
    Copy-Item (Join-Path $projectRoot 'INSTALL.ru.txt') $output
    $metadata = [ordered]@{
        application = 'YummyGameBar'
        architecture = 'x64'
        source_commit = $env:GITHUB_SHA
        workflow_run = $env:GITHUB_RUN_ID
        certificate_thumbprint = $certificate.Thumbprint
        certificate_expires = $certificate.NotAfter.ToUniversalTime().ToString('o')
        packages = @($packages | ForEach-Object {
            [ordered]@{ name = $_.Name; sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash }
        })
    }
    $metadata | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $output 'build-info.json') -Encoding UTF8
    Write-Host "Installable package ready: $output"
}
finally {
    if ($certificate) { Remove-Item "Cert:\CurrentUser\My\$($certificate.Thumbprint)" -ErrorAction SilentlyContinue }
}
