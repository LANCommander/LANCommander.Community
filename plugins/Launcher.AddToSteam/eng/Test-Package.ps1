[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $PackagePath,
    [Parameter(Mandatory)][string] $ExpectedVersion
)

$ErrorActionPreference = 'Stop'
$name = 'LANCommander.Community.Launcher.AddToSteam'
$package = (Get-Item -LiteralPath $PackagePath).FullName
Add-Type -AssemblyName System.IO.Compression.FileSystem

$archive = [IO.Compression.ZipFile]::OpenRead($package)
try {
    $files = @($archive.Entries | Where-Object { $_.FullName.StartsWith('lib/') -and $_.Name } | ForEach-Object FullName)
    if ($files.Count -ne 1 -or $files[0] -cne "lib/net10.0/$name.dll") {
        throw "The package must hold only the plugin's own assembly; found $($files -join ', ')."
    }
    foreach ($file in @('README.md', 'icon.png')) {
        if (-not $archive.GetEntry($file)) { throw "Missing from the package: $file" }
    }
    $reader = [IO.StreamReader]::new(@($archive.Entries | Where-Object FullName -Like '*.nuspec')[0].Open())
    try { [xml] $nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if ($nuspec.SelectNodes("//*[local-name()='dependency']").Count -gt 0) {
        throw 'The launcher does not restore package dependencies, so the package must not declare any.'
    }
}
finally { $archive.Dispose() }

$variables = @{
    LANCOMMANDER_ADDTOSTEAM_PACKAGE_PATH = $package
    LANCOMMANDER_ADDTOSTEAM_PACKAGE_VERSION = $ExpectedVersion
    LANCOMMANDER_ADDTOSTEAM_PACKAGE_TEST_ROOT = Join-Path ([IO.Path]::GetTempPath()) "add-to-steam-package-$([Guid]::NewGuid().ToString('N'))"
}
$previous = @{}
foreach ($variable in $variables.Keys) { $previous[$variable] = [Environment]::GetEnvironmentVariable($variable) }
$testRoot = $variables.LANCOMMANDER_ADDTOSTEAM_PACKAGE_TEST_ROOT
try {
    New-Item -ItemType Directory -Path $testRoot | Out-Null
    foreach ($variable in $variables.Keys) { [Environment]::SetEnvironmentVariable($variable, $variables[$variable]) }
    & dotnet test (Join-Path $PSScriptRoot "../tests/$name.HostLoader.Tests/$name.HostLoader.Tests.csproj") -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'The package failed the launcher installation and loading tests.' }
}
finally {
    foreach ($variable in $previous.Keys) { [Environment]::SetEnvironmentVariable($variable, $previous[$variable]) }
    if (Test-Path -LiteralPath $testRoot) { Remove-Item -LiteralPath $testRoot -Recurse -Force }
}
Write-Output "Verified Launcher.AddToSteam payload, installation and loading: $PackagePath"
