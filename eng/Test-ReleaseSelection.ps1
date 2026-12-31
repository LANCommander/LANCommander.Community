$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'PluginRelease.psm1') -Force

function Assert-Equal {
    param($Expected, $Actual, [string] $Name)
    if (($Expected | ConvertTo-Json -Compress -Depth 5) -cne ($Actual | ConvertTo-Json -Compress -Depth 5)) {
        throw "$Name failed. Expected '$Expected'; got '$Actual'."
    }
}

function Assert-Fails {
    param([scriptblock] $Action, [string] $Name)
    try { & $Action } catch { return }
    throw "$Name unexpectedly succeeded."
}

$single = @(Resolve-PluginSelection -Plugins @('Server.Mcp'))
Assert-Equal 'Server.Mcp' $single[0].key 'Single-component selection'
Assert-Equal '0.3.0' $single[0].version 'Single-component version'

$tag = @(Resolve-PluginSelection -Tag 'launcher-mqtt-v0.2.4')
Assert-Equal 'Launcher.MQTT' $tag[0].key 'Component-tag selection'
Assert-Equal '0.2.4' $tag[0].version 'Component-tag SemVer'

$quake = @(Resolve-PluginSelection -Tag 'server-quake3-v0.1.0')
Assert-Equal 'Server.Quake3' $quake[0].key 'Quake component-tag selection'
Assert-Equal '0.1.0' $quake[0].version 'Quake stable version'
Assert-Equal 6 @(Get-PluginRegistry).Count 'Complete component registry'
$discord = @(Resolve-PluginSelection -Tag 'server-discordwebhook-v0.1.1')
Assert-Equal 'Server.DiscordWebhook' $discord[0].key 'Discord independent component selection'
Assert-Equal '0.1.1' $discord[0].version 'Discord stable version'
$steam = @(Resolve-PluginSelection -Tag 'launcher-addtosteam-v0.1.0')
Assert-Equal 'Launcher.AddToSteam' $steam[0].key 'Add to Steam independent component selection'
Assert-Equal '0.1.0' $steam[0].version 'Add to Steam stable version'

$batch = @(Resolve-PluginSelection -Plugins @('Server.Mcp', 'Server.RecompCatalog', 'Launcher.MQTT'))
Assert-Equal @('Server.Mcp', 'Server.RecompCatalog', 'Launcher.MQTT') @($batch | ForEach-Object key) 'Coordinated LC batch'
Assert-Equal @('0.3.0', '0.4.6', '0.2.4') @($batch | ForEach-Object version) 'Independent batch versions'

$all = @(Resolve-PluginSelection -Plugins @('Server.Mcp', 'Server.RecompCatalog', 'Launcher.MQTT', 'Server.Quake3', 'Server.DiscordWebhook', 'Launcher.AddToSteam'))
Assert-Equal @('0.3.0', '0.4.6', '0.2.4', '0.1.0', '0.1.1', '0.1.0') @($all | ForEach-Object version) 'Six-component stable independent versions'
$quakeMetadata = @(Get-PluginRegistry | Where-Object key -CEQ 'Server.Quake3')[0]
Assert-Equal '2.2.1' $quakeMetadata.minimumHostVersion 'Published Quake host API baseline'
Assert-Equal '2.2.1' $quakeMetadata.hostPackageVersion 'Quake package host baseline'

$repositoryRoot = Split-Path $PSScriptRoot -Parent
[xml] $packageVersions = Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Packages.props') -Raw
$hostVersion = $packageVersions.Project.PropertyGroup.LANCommanderPackageVersion
Assert-Equal '2.2.1' $hostVersion 'Shared published host package baseline'
foreach ($component in @(Get-PluginRegistry)) {
    Assert-Equal $hostVersion $component.minimumHostVersion "$($component.key) minimum host baseline"
    Assert-Equal $hostVersion $component.hostPackageVersion "$($component.key) package host baseline"
}
$launcherMetadata = @(Get-PluginRegistry | Where-Object key -CEQ 'Launcher.MQTT')[0]
Assert-Equal 'nupkg' $launcherMetadata.artifactFormat 'Launcher NuGet artifact'
Assert-Equal @('LANCommander.Plugin', 'LANCommander.Plugin.Launcher') @($launcherMetadata.packageTypes) 'Launcher discovery types'
Assert-Equal $hostVersion $launcherMetadata.maximumHostVersion 'Exact launcher host compatibility'
$sourcePin = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'lancommander-source.json') -Raw | ConvertFrom-Json
Assert-Equal "v$hostVersion" $sourcePin.tag 'Launcher source tag matches package baseline'
Assert-Equal '629dc91b445b9d54525d42c044f850f64d85eda4' $sourcePin.commit 'Released 2.2.1 launcher source'
foreach ($component in @(Get-PluginRegistry)) {
    Assert-Equal $sourcePin.commit $component.hostSourceCommit "$($component.key) released host source"
}

foreach ($key in @('Server.RecompCatalog', 'Launcher.MQTT')) {
    $component = @(Get-PluginRegistry | Where-Object key -CEQ $key)[0]
    foreach ($field in @('project', 'packageId', 'assemblyName', 'rootNamespace')) {
        $invalid = $component | ConvertTo-Json -Depth 5 | ConvertFrom-Json
        $invalid.$field = if ($field -eq 'project') {
            "plugins/$key/LANCommander.Community.$key.Plugin/LANCommander.Community.$key.Plugin.csproj"
        }
        else { "LANCommander.Community.$key.Plugin" }
        Assert-Fails { Assert-PluginComponentIdentity $invalid } "$key rejects legacy $field"
    }
    $wrongHost = $component | ConvertTo-Json -Depth 5 | ConvertFrom-Json
    $wrongHost.host = if ($component.host -ceq 'Server') { 'Launcher' } else { 'Server' }
    Assert-Fails { Assert-PluginComponentIdentity $wrongHost } "$key rejects mismatched host"
}
Assert-Fails { Resolve-PluginSelection -Tag 'server-recompcatalog-v0.4.3' } 'Published old Recomp version cannot select renamed output'
Assert-Fails { Resolve-PluginSelection -Tag 'launcher-mqtt-v0.2.1' } 'Published old launcher version cannot select renamed output'
Assert-Fails { Resolve-PluginSelection -Tag 'server-mcp-v0.2.2' } 'Published MCP version cannot select changed metadata'
Assert-Fails { Resolve-PluginSelection -Tag 'server-quake3-v0.1.0-beta.1' } 'Published Quake version cannot select changed metadata'

foreach ($version in @('1.2.3', '0.3.0-beta.1', '1.2.3-rc.2+build.7')) {
    if (-not (Test-PluginSemVer $version)) { throw "Valid SemVer was rejected: $version" }
}
foreach ($version in @('01.2.3', '1.02.3', '1.2', '1.2.3-', '1.2.3-01', 'v1.2.3')) {
    if (Test-PluginSemVer $version) { throw "Invalid SemVer was accepted: $version" }
}

foreach ($case in @(
        @('1.0.0', '0.9.9', 1), @('0.2.10', '0.2.9', 1), @('1.0.0', '1.0.0-rc.1', 1),
        @('1.0.0-beta.2', '1.0.0-beta.10', -1), @('1.0.0-alpha', '1.0.0-alpha.1', -1),
        @('1.0.0-1', '1.0.0-alpha', -1), @('1.0.0+build.2', '1.0.0+build.1', 0))) {
    Assert-Equal $case[2] (Compare-PluginSemVer $case[0] $case[1]) "SemVer precedence $($case[0]) vs $($case[1])"
}

$changelog = "# Changelog`n`n## 0.3.0`n`n- New thing.`n`n## 0.2.0`n`n## 0.1.0`n`n- Old thing."
Assert-Equal '- New thing.' (Get-PluginChangelogSection -Changelog $changelog -Version '0.3.0') 'Changelog section'
Assert-Equal '' (Get-PluginChangelogSection -Changelog $changelog -Version '0.2.0') 'Empty changelog section'
Assert-Equal $null (Get-PluginChangelogSection -Changelog $changelog -Version '0.4.0') 'Missing changelog section'

$mcp = @(Get-PluginRegistry | Where-Object key -CEQ 'Server.Mcp')[0]
$mcpSource = 'plugins/Server.Mcp/src/LANCommander.Community.Server.Mcp/Plugin.cs'
Assert-Equal 0 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @('README.md', 'plugins/Server.McpOther/x.cs') -BaseVersion '0.2.0' -HeadVersion '0.2.0' -Changelog '').Count 'Unchanged plugin needs no bump'
Assert-Equal 0 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.2.0' -HeadVersion '0.3.0' -Changelog $changelog).Count 'Bumped plugin with changelog'
Assert-Equal 0 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion $null -HeadVersion '0.3.0' -Changelog $changelog).Count 'New plugin with changelog'
Assert-Equal 1 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.3.0' -HeadVersion '0.3.0' -Changelog $changelog).Count 'Changed plugin without bump'
Assert-Equal 1 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.3.0' -HeadVersion '0.2.0' -Changelog "## 0.2.0`n- x").Count 'Changed plugin with lower version'
Assert-Equal 1 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.2.0' -HeadVersion '0.4.0' -Changelog $changelog).Count 'Bumped plugin without changelog section'
Assert-Equal 1 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.1.0' -HeadVersion '0.2.0' -Changelog $changelog).Count 'Bumped plugin with empty changelog section'
Assert-Equal 1 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.2.0' -HeadVersion '0.3.0' -Changelog $null).Count 'Bumped plugin with missing changelog'
Assert-Equal 2 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($mcpSource) -BaseVersion '0.2.0' -HeadVersion '0.2.0' -Changelog $null).Count 'Neither bump nor changelog'

$exempt = @(
    'plugins/Server.Mcp/README.md', 'plugins/Server.Mcp/CHANGELOG.MD', 'plugins/Server.Mcp/docs/guide.md',
    'plugins/Server.Mcp/tests/setup.test.mjs',
    'plugins/Server.Mcp/tests/LANCommander.Community.Server.Mcp.Tests/ToolTests.cs',
    'plugins/Server.Mcp/LANCommander.Community.Server.Mcp.Host.Tests/Fixtures/a.json')
Assert-Equal 0 @(Get-PluginVersionedChanges -Plugin $mcp -ChangedFiles $exempt).Count 'Markdown and test changes are exempt'
Assert-Equal 0 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles $exempt -BaseVersion '0.2.0' -HeadVersion '0.2.0' -Changelog $null).Count 'Exempt-only change needs no bump'
$versioned = @(
    $mcpSource, 'plugins/Server.Mcp/version.txt', 'plugins/Server.Mcp/eng/Test-Package.ps1',
    'plugins/Server.Mcp/src/LANCommander.Community.Server.Mcp/Pages/setup.mjs',
    'plugins/Server.Mcp/src/LANCommander.Community.Server.Mcp/TestsHelper.cs')
Assert-Equal $versioned.Count @(Get-PluginVersionedChanges -Plugin $mcp -ChangedFiles $versioned).Count 'Non-test, non-markdown changes require a bump'
Assert-Equal 1 @(Get-PluginVersionBumpErrors -Plugin $mcp -ChangedFiles @($exempt + $mcpSource) -BaseVersion '0.3.0' -HeadVersion '0.3.0' -Changelog $changelog).Count 'Mixed change still requires a bump'

Assert-Fails { Resolve-PluginSelection -Plugins @('Server.Unknown') } 'Unknown component'
Assert-Fails { Resolve-PluginSelection -Plugins @('Server.Mcp', 'Server.Mcp') } 'Duplicate component'
Assert-Fails { Resolve-PluginSelection -Tag 'server-mcp-v0.2.0' } 'Tag/version mismatch'
Assert-Fails { Resolve-PluginSelection -Tag 'plugin-v0.2.1' } 'Unknown tag component'
Assert-Fails { Resolve-PluginSelection -Tag 'server-mcp-v0.2.1-beta.01' } 'Malformed prerelease'
Assert-Fails { Resolve-PluginSelection -Plugins @('Server.RecompCatalog') -Tag 'server-mcp-v0.2.1' } 'Conflicting tag and selection'
Assert-Fails { Resolve-PluginSelection } 'Missing selection'

$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) "plugin-registry-$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'eng') | Out-Null
try {
    $modulePath = Join-Path $fixtureRoot 'eng/RegistryFixture.psm1'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PluginRelease.psm1') -Destination $modulePath
    Import-Module $modulePath -Prefix Fixture -Force
    $registry = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'plugins.json') -Raw | ConvertFrom-Json
    $extra = $registry.plugins[0] | ConvertTo-Json -Depth 5 | ConvertFrom-Json
    $extra.key = 'Server.Example'
    $extra.tagPrefix = 'server-example'
    $extra.project = 'plugins/Server.Example/LANCommander.Community.Server.Example/LANCommander.Community.Server.Example.csproj'
    $extra.packageId = $extra.assemblyName = $extra.rootNamespace = 'LANCommander.Community.Server.Example'
    $registry.plugins += $extra
    $registry | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $fixtureRoot 'eng/plugins.json')
    Assert-Equal (@(Get-PluginRegistry).Count + 1) @(Get-FixturePluginRegistry).Count 'Registry accepts a new canonical component without editing an allowlist'
    $extra.tagPrefix = $registry.plugins[0].tagPrefix
    $registry | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $fixtureRoot 'eng/plugins.json')
    Assert-Fails { Get-FixturePluginRegistry } 'Registry rejects ambiguous tag prefixes'
}
finally {
    Remove-Module RegistryFixture -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
}

Assert-Fails { & (Join-Path $PSScriptRoot 'Build-Plugin.ps1') -Plugin Server.Unknown } 'Build rejects unknown registry key'
Assert-Fails { & (Join-Path $PSScriptRoot 'Validate-Plugin.ps1') -Plugin Server.Unknown } 'Validation rejects unknown registry key'
Assert-Fails {
    & (Join-Path $PSScriptRoot 'Test-NuGetPackage.ps1') -Plugin Server.Unknown -PackagePath missing.nupkg -ExpectedVersion 1.0.0
} 'Package validation rejects unknown registry key'

Write-Output 'Release selection tests passed.'
