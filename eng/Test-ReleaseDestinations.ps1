$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path $PSScriptRoot -Parent
Import-Module (Join-Path $PSScriptRoot 'ReleaseDestinations.psm1') -Force

function Assert-Fails {
    param([scriptblock] $Action, [string] $ExpectedText, [string] $Name)
    try { & $Action } catch {
        if ($_.Exception.Message -notlike "*$ExpectedText*") {
            throw "$Name failed for the wrong reason: $($_.Exception.Message)"
        }
        return
    }
    throw "$Name unexpectedly succeeded."
}

$releaseWorkflow = Get-Content -LiteralPath (Join-Path $repositoryRoot '.github/workflows/release-plugin.yml') -Raw
$callerWorkflow = Get-Content -LiteralPath (Join-Path $repositoryRoot '.github/workflows/release.yml') -Raw
$componentJob = [regex]::Match($callerWorkflow, '(?ms)^  component-release:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)').Groups['body'].Value
if ($componentJob -notmatch 'needs:\s+plan' -or
    $componentJob -notmatch 'plugin:\s+\$\{\{\s*needs\.plan\.outputs\.plugin\s*\}\}' -or
    $componentJob -notmatch 'packages:\s+write' -or
    $componentJob -notmatch 'id-token:\s+write' -or
    $componentJob -match 'secrets:|nuget_api_key' -or
    $componentJob -notmatch 'uses:\s+\./\.github/workflows/release-plugin\.yml' -or
    ([regex]::Matches($callerWorkflow, 'uses:\s+\./\.github/workflows/release-plugin\.yml')).Count -ne 1 -or
    $releaseWorkflow -notmatch 'group:\s+plugin-release-\$\{\{\s*inputs\.plugin\s*\}\}') {
    throw 'All registered releases must use one plan-selected workflow with per-plugin concurrency, package and OIDC permissions and no forwarded NuGet.org secret.'
}
$trustedPublishingJob = [regex]::Match($releaseWorkflow, '(?ms)^  nuget-trusted-publishing:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)').Groups['body'].Value
$buildJob = [regex]::Match($releaseWorkflow, '(?ms)^  build:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)').Groups['body'].Value
if ($releaseWorkflow -notmatch 'workflow_call:' -or
    $releaseWorkflow -cmatch 'secrets\.nuget_api_key|nuget_api_key:|secrets\.NUGET_API_KEY' -or
    $trustedPublishingJob -notmatch 'NUGET_USER:\s+\$\{\{\s*vars\.NUGET_USER\s*\}\}' -or
    $trustedPublishingJob -notmatch 'permissions:\s*\{\}' -or
    $trustedPublishingJob -notmatch 'configured=true' -or $trustedPublishingJob -notmatch 'configured=false' -or
    $buildJob -match 'NUGET_API_KEY|id-token' -or
    $buildJob -notmatch 'NUGET_ORG_CONFIGURED:\s+\$\{\{\s*needs\.nuget-trusted-publishing\.outputs\.configured\s*\}\}' -or
    $releaseWorkflow -notmatch "if:\s+needs\.build\.outputs\.github_packages_eligible == 'true'" -or
    $releaseWorkflow -notmatch "if:\s+needs\.build\.outputs\.nuget_org_eligible == 'true' && needs\.build\.outputs\.nuget_org_configured == 'true'" -or
    $releaseWorkflow -notmatch "if:\s+needs\.build\.outputs\.nuget_org_eligible == 'true' && needs\.build\.outputs\.nuget_org_configured != 'true'" -or
    $releaseWorkflow -notmatch 'artifact_name:\s+\$\{\{\s*steps\.destinations\.outputs\.artifact_name\s*\}\}' -or
    $releaseWorkflow -notmatch 'name:\s+\$\{\{\s*needs\.build\.outputs\.artifact_name\s*\}\}' -or
    $releaseWorkflow -notmatch 'RELEASE_ARTIFACT_NAME:\s+plugin-release-\$\{\{\s*inputs\.plugin\s*\}\}-\$\{\{\s*github\.run_id\s*\}\}-\$\{\{\s*github\.run_attempt\s*\}\}' -or
    @([regex]::Matches($releaseWorkflow, '(?m)^\s+environment:')).Count -ne 1) {
    throw 'The tag release must share one validated artifact and automatically gate feeds on registry eligibility and trusted publishing configuration.'
}
foreach ($job in @('publish-github-packages', 'publish-nuget-org')) {
    $body = [regex]::Match($releaseWorkflow, "(?ms)^  ${job}:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)").Groups['body'].Value
    if (-not $body -or $body -notmatch 'actions/download-artifact@' -or $body -match 'dotnet pack|Validate-Plugin\.ps1') {
        throw "$job must promote the build artifact without rebuilding."
    }
}
$githubJob = [regex]::Match($releaseWorkflow, '(?ms)^  publish-github-packages:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)').Groups['body'].Value
if ($githubJob -notmatch 'packages:\s+write' -or $githubJob -notmatch "contents:\s+read" -or $githubJob -match 'NUGET_API_KEY') {
    throw 'GitHub Packages credentials must be limited to the package job and must not depend on a NuGet.org key.'
}
$nugetJob = [regex]::Match($releaseWorkflow, '(?ms)^  publish-nuget-org:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)').Groups['body'].Value
if ($nugetJob -notmatch '(?m)^    environment:\s+release\s*$' -or
    $nugetJob -notmatch 'id-token:\s+write' -or
    $nugetJob -notmatch 'uses:\s+NuGet/login@[0-9a-f]{40}\b' -or
    $nugetJob -notmatch 'user:\s+\$\{\{\s*vars\.NUGET_USER\s*\}\}' -or
    $nugetJob -notmatch 'NUGET_API_KEY:\s+\$\{\{\s*steps\.nuget-login\.outputs\.NUGET_API_KEY\s*\}\}' -or
    $nugetJob -match 'secrets\.|packages:\s+write') {
    throw 'NuGet.org must use trusted publishing (OIDC via NuGet/login) in the release environment, only in its package publishing job.'
}
foreach ($job in @('nuget-trusted-publishing', 'build', 'publish', 'publish-github-packages', 'nuget-org-skipped', 'nuget-org-not-eligible')) {
    $body = [regex]::Match($releaseWorkflow, "(?ms)^  ${job}:\r?\n(?<body>.*?)(?=^  [A-Za-z0-9_-]+:|\z)").Groups['body'].Value
    if ($body -match 'id-token|environment:') {
        throw "$job must not request OIDC tokens or the release environment; only publish-nuget-org may."
    }
}
if ($callerWorkflow -match 'secrets:|NUGET_API_KEY' -or
    @([regex]::Matches($callerWorkflow, 'id-token:\s+write')).Count -ne 1) {
    throw 'The tag caller must grant the OIDC permission ceiling to the shared component job and forward no NuGet.org secret.'
}
if ((Test-Path -LiteralPath (Join-Path $repositoryRoot '.github/workflows/publish-nuget.yml')) -or
    (Test-Path -LiteralPath (Join-Path $repositoryRoot '.github/workflows/publish-github-packages.yml'))) {
    throw 'Separate manual feed publication workflows must not remain.'
}

$serverUnconfigured = Get-ReleaseDestinationPlan -Plugin Server.Mcp -NuGetOrgConfigured $false
if (-not $serverUnconfigured.publishToGitHubPackages -or $serverUnconfigured.publishToNuGetOrg -or
    $serverUnconfigured.nugetOrgSkipReason -notmatch 'intentionally skipped') {
    throw 'Server releases must always select GitHub Packages and report the unconfigured NuGet.org skip.'
}
$serverConfigured = Get-ReleaseDestinationPlan -Plugin Server.RecompCatalog -NuGetOrgConfigured $true
if (-not $serverConfigured.publishToGitHubPackages -or -not $serverConfigured.publishToNuGetOrg) {
    throw 'A server release with NuGet.org configured must target both package feeds.'
}
$quakeConfigured = Get-ReleaseDestinationPlan -Plugin Server.Quake3 -NuGetOrgConfigured $true
if (-not $quakeConfigured.publishToGitHubPackages -or -not $quakeConfigured.publishToNuGetOrg) {
    throw 'Quake3 nupkg must remain eligible for both package feeds.'
}
$launcherConfigured = Get-ReleaseDestinationPlan -Plugin Launcher.MQTT -NuGetOrgConfigured $true
if ($launcherConfigured.artifactFormat -cne 'nupkg' -or
    -not $launcherConfigured.publishToGitHubPackages -or
    -not $launcherConfigured.publishToNuGetOrg) {
    throw 'Launcher NuGet releases with NuGet.org configured must select both feeds.'
}
$launcherUnconfigured = Get-ReleaseDestinationPlan -Plugin Launcher.MQTT -NuGetOrgConfigured $false
if (-not $launcherUnconfigured.publishToGitHubPackages -or $launcherUnconfigured.publishToNuGetOrg -or
    $launcherUnconfigured.nugetOrgSkipReason -notmatch 'intentionally skipped') {
    throw 'Launcher releases without NuGet.org configured must select GitHub Packages and report the NuGet.org skip.'
}
Assert-Fails {
    Get-ReleaseDestinationPlan -Plugin Server.Unknown -NuGetOrgConfigured $true
} "Unknown release component 'Server.Unknown'." 'Unknown release component'

Write-Output 'Automatic release destination selection tests passed.'
