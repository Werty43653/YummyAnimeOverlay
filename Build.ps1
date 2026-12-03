[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string]$MSBuildPath,
    [string]$WindowsSdkVersion = '10.0.22621.0'
)
$ErrorActionPreference = 'Stop'
if (-not $MSBuildPath) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'Visual Studio with UWP tools is required. Read README.ru.md.' }
    $MSBuildPath = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
if (-not $MSBuildPath -or -not (Test-Path $MSBuildPath)) { throw 'MSBuild.exe was not found.' }
$project = Join-Path $PSScriptRoot 'YummyGameBar.sln'
& $MSBuildPath $project /restore /t:Build /m "/p:Configuration=$Configuration" /p:Platform=x64 "/p:TargetPlatformVersion=$WindowsSdkVersion" /p:AppxPackageSigningEnabled=false
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
Write-Host 'Build completed. Open the solution in Visual Studio and use Build > Deploy Solution to install locally.'
