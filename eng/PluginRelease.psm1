function Assert-PluginComponentIdentity {
    param([Parameter(Mandatory)] $Plugin)

    $expected = "LANCommander.Community.$($Plugin.key)"
    if ($Plugin.key -cnotmatch '^(Server|Launcher)\.[A-Za-z][A-Za-z0-9]*$' -or
        $Plugin.host -cne $Plugin.key.Split('.')[0] -or
        [IO.Path]::GetFileNameWithoutExtension($Plugin.project) -cne $expected -or
        $Plugin.packageId -cne $expected -or $Plugin.assemblyName -cne $expected -or
        $Plugin.rootNamespace -cne $expected) {
        throw "Component '$($Plugin.key)' must use '$expected' for its entry project, package, assembly and namespace (no .Plugin suffix)."
    }
}

function Get-PluginRegistry {
    $path = Join-Path (Split-Path $PSScriptRoot -Parent) 'eng\plugins.json'
    $registry = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    if ($registry.schemaVersion -ne 1 -or @($registry.plugins).Count -eq 0) {
        throw "Unsupported or incomplete plugin registry: $path"
    }

    $keys = @($registry.plugins | ForEach-Object key)
    if (@($keys | Select-Object -Unique).Count -ne $keys.Count) {
        throw 'Plugin registry contains duplicate keys.'
    }
    $prefixes = @($registry.plugins | ForEach-Object tagPrefix)
    if (@($prefixes | Select-Object -Unique).Count -ne $prefixes.Count -or
        @($prefixes | Where-Object { $_ -cnotmatch '^[a-z0-9]+(?:-[a-z0-9]+)*$' }).Count -gt 0) {
        throw 'Plugin registry tag prefixes must be unique lowercase tag components.'
    }
    foreach ($plugin in $registry.plugins) {
        Assert-PluginComponentIdentity $plugin
    }
    return $registry.plugins
}

function Test-PluginSemVer {
    param([Parameter(Mandatory)][string] $Version)

    $pattern = '^(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)(?:-(?<pre>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+(?<build>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$'
    $match = [regex]::Match($Version, $pattern)
    if (-not $match.Success) {
        return $false
    }

    if ($match.Groups['pre'].Success) {
        foreach ($identifier in $match.Groups['pre'].Value.Split('.')) {
            if ($identifier -match '^[0-9]+$' -and $identifier.Length -gt 1 -and $identifier.StartsWith('0')) {
                return $false
            }
        }
    }

    return $true
}

function Compare-PluginSemVer {
    param(
        [Parameter(Mandatory)][string] $Left,
        [Parameter(Mandatory)][string] $Right
    )

    foreach ($version in @($Left, $Right)) {
        if (-not (Test-PluginSemVer $version)) { throw "Invalid SemVer '$version'." }
    }

    # SemVer 2.0.0 precedence: build metadata is ignored.
    $leftCore, $leftPre = ($Left -split '\+', 2)[0] -split '-', 2
    $rightCore, $rightPre = ($Right -split '\+', 2)[0] -split '-', 2
    $leftParts = @($leftCore.Split('.') | ForEach-Object { [bigint]::Parse($_) })
    $rightParts = @($rightCore.Split('.') | ForEach-Object { [bigint]::Parse($_) })
    for ($i = 0; $i -lt 3; $i++) {
        $result = $leftParts[$i].CompareTo($rightParts[$i])
        if ($result -ne 0) { return [Math]::Sign($result) }
    }

    if (-not $leftPre -and -not $rightPre) { return 0 }
    if (-not $leftPre) { return 1 }
    if (-not $rightPre) { return -1 }

    $leftIds = $leftPre.Split('.')
    $rightIds = $rightPre.Split('.')
    for ($i = 0; $i -lt [Math]::Min($leftIds.Count, $rightIds.Count); $i++) {
        $leftNumeric = $leftIds[$i] -match '^[0-9]+$'
        $rightNumeric = $rightIds[$i] -match '^[0-9]+$'
        if ($leftNumeric -and $rightNumeric) {
            $result = [bigint]::Parse($leftIds[$i]).CompareTo([bigint]::Parse($rightIds[$i]))
        }
        elseif ($leftNumeric) { $result = -1 }
        elseif ($rightNumeric) { $result = 1 }
        else { $result = [string]::CompareOrdinal($leftIds[$i], $rightIds[$i]) }
        if ($result -ne 0) { return [Math]::Sign($result) }
    }
    return [Math]::Sign($leftIds.Count.CompareTo($rightIds.Count))
}

function Get-PluginChangelogSection {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string] $Changelog,
        [Parameter(Mandatory)][string] $Version
    )

    $section = [System.Collections.Generic.List[string]]::new()
    $found = $false
    foreach ($line in $Changelog -split "\r?\n") {
        if ($line -ceq "## $Version") { $found = $true; continue }
        if ($found -and $line -match '^##\s+') { break }
        if ($found) { $section.Add($line) }
    }
    if (-not $found) { return $null }
    return ($section -join "`n").Trim()
}

function Get-PluginVersionedChanges {
    # Files under the component directory that require a version bump.
    # Markdown files and test projects/directories are exempt.
    param(
        [Parameter(Mandatory)] $Plugin,
        [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $ChangedFiles
    )

    $pluginDirectory = ($Plugin.versionFile -replace '[^/]+$', '')
    return @($ChangedFiles | Where-Object {
        $_.StartsWith($pluginDirectory, [StringComparison]::Ordinal) -and
        $_ -notmatch '(?i)\.md$' -and
        $_.Substring($pluginDirectory.Length) -notmatch '(?i)(^|/)(tests?|[^/]+\.Tests)/'
    })
}

function Get-PluginVersionBumpErrors {
    param(
        [Parameter(Mandatory)] $Plugin,
        [Parameter(Mandatory)][AllowEmptyCollection()][string[]] $ChangedFiles,
        [AllowNull()][AllowEmptyString()][string] $BaseVersion,
        [AllowNull()][AllowEmptyString()][string] $HeadVersion,
        [AllowNull()][AllowEmptyString()][string] $Changelog
    )

    $pluginDirectory = ($Plugin.versionFile -replace '[^/]+$', '')
    if (@(Get-PluginVersionedChanges -Plugin $Plugin -ChangedFiles $ChangedFiles).Count -eq 0) { return @() }

    $errors = [System.Collections.Generic.List[string]]::new()
    $changelogPath = $pluginDirectory + 'CHANGELOG.md'
    if (-not $HeadVersion -or -not (Test-PluginSemVer $HeadVersion)) {
        $errors.Add("$($Plugin.key) changed but $($Plugin.versionFile) is missing or not valid SemVer.")
        return @($errors)
    }
    if ($BaseVersion -and (Test-PluginSemVer $BaseVersion) -and (Compare-PluginSemVer $HeadVersion $BaseVersion) -le 0) {
        $errors.Add("$($Plugin.key) changed but $($Plugin.versionFile) was not bumped (base $BaseVersion, now $HeadVersion). Increase the version.")
    }
    if ($null -eq $Changelog) {
        $errors.Add("$($Plugin.key) changed but $changelogPath does not exist.")
    }
    elseif (-not (Get-PluginChangelogSection -Changelog $Changelog -Version $HeadVersion)) {
        $errors.Add("$($Plugin.key) changed but $changelogPath has no non-empty '## $HeadVersion' section.")
    }
    return @($errors)
}

function Get-PluginVersion {
    param([Parameter(Mandatory)] $Plugin)

    $repositoryRoot = Split-Path $PSScriptRoot -Parent
    $path = Join-Path $repositoryRoot $Plugin.versionFile
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing version file for $($Plugin.key): $path"
    }

    $version = (Get-Content -LiteralPath $path -Raw).Trim()
    if (-not (Test-PluginSemVer $version)) {
        throw "Invalid SemVer '$version' in $path."
    }
    return $version
}

function Assert-ReleaseWorkflowContext {
    param(
        [Parameter(Mandatory)][string] $Tag,
        [Parameter(Mandatory)][AllowNull()][AllowEmptyString()][string] $Repository,
        [Parameter(Mandatory)][string] $ExpectedRepository,
        [Parameter(Mandatory)][AllowNull()][AllowEmptyString()][string] $Actions,
        [Parameter(Mandatory)][AllowNull()][AllowEmptyString()][string] $EventName,
        [Parameter(Mandatory)][AllowNull()][AllowEmptyString()][string] $Ref
    )

    $tagPush = $EventName -ceq 'push' -and $Ref -ceq "refs/tags/$Tag"
    $mainRecovery = $EventName -ceq 'workflow_dispatch' -and $Ref -ceq 'refs/heads/main'
    if ($Actions -cne 'true' -or $Repository -cne $ExpectedRepository -or
        (-not $tagPush -and -not $mainRecovery)) {
        throw 'Publication must run through the protected GitHub Actions workflow for an exact component tag or main-branch recovery dispatch.'
    }
}

function Assert-ReleaseSourceCheckout {
    param(
        [Parameter(Mandatory)][string] $Tag,
        [Parameter(Mandatory)][string] $TagCommit,
        [Parameter(Mandatory)][string] $HeadCommit,
        [Parameter(Mandatory)][string] $WorkflowCommit,
        [Parameter(Mandatory)][string] $EventName,
        [Parameter(Mandatory)][string] $Ref,
        [Parameter(Mandatory)][bool] $TagIsAncestorOfMain
    )

    $tagCheckout = $EventName -ceq 'push' -and $Ref -ceq "refs/tags/$Tag" -and
        $HeadCommit -ceq $TagCommit -and $WorkflowCommit -ceq $TagCommit
    $mainRecoveryCheckout = $EventName -ceq 'workflow_dispatch' -and
        $Ref -ceq 'refs/heads/main' -and $HeadCommit -ceq $WorkflowCommit
    if (-not $TagIsAncestorOfMain -or (-not $tagCheckout -and -not $mainRecoveryCheckout)) {
        throw 'Publisher checkout must be the exact release tag or the main-branch recovery workflow commit, with the tag reachable from main.'
    }
}

function Resolve-PluginSelection {
    [CmdletBinding()]
    param(
        [string[]] $Plugins,
        [string] $Tag
    )

    $registry = @(Get-PluginRegistry)
    if ($Tag) {
        $tagMatch = [regex]::Match($Tag, '^(?<prefix>[a-z0-9-]+)-v(?<version>.+)$')
        if (-not $tagMatch.Success -or -not (Test-PluginSemVer $tagMatch.Groups['version'].Value)) {
            throw "Release tag '$Tag' is not a component-qualified SemVer tag."
        }

        $component = @($registry | Where-Object tagPrefix -CEQ $tagMatch.Groups['prefix'].Value)
        if ($component.Count -ne 1) {
            throw "Unknown release tag component '$($tagMatch.Groups['prefix'].Value)'."
        }

        $version = $tagMatch.Groups['version'].Value
        $configuredVersion = Get-PluginVersion $component[0]
        if ($configuredVersion -cne $version) {
            throw "Tag version '$version' does not match $($component[0].versionFile) ($configuredVersion)."
        }
        if ($Plugins -and ($Plugins.Count -ne 1 -or $Plugins[0] -cne $component[0].key)) {
            throw "Tag '$Tag' selects $($component[0].key); it cannot be combined with a different plugin selection."
        }

        return @([pscustomobject]@{ key = $component[0].key; tag = $Tag; version = $version })
    }

    if (-not $Plugins -or $Plugins.Count -eq 0) {
        throw 'Specify one or more allowlisted -Plugins, or a component-qualified -Tag.'
    }

    $selected = [System.Collections.Generic.List[object]]::new()
    foreach ($key in $Plugins) {
        $component = @($registry | Where-Object key -CEQ $key)
        if ($component.Count -ne 1) {
            throw "Unknown plugin '$key'. Select only keys in eng/plugins.json."
        }
        if (@($selected | Where-Object key -CEQ $key).Count -gt 0) {
            throw "Plugin '$key' was selected more than once."
        }
        $selected.Add([pscustomobject]@{
            key = $component[0].key
            version = Get-PluginVersion $component[0]
        })
    }

    return @($selected.ToArray())
}

function Get-ImpactedPlugins {
    param([Parameter(Mandatory)][AllowEmptyCollection()][string[]] $ChangedPaths)

    $registry = @(Get-PluginRegistry)
    $selected = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($path in $ChangedPaths) {
        $normalized = $path.Replace('\', '/')
        $component = @($registry | Where-Object { $normalized.StartsWith("plugins/$($_.key)/", [StringComparison]::Ordinal) })
        if ($component.Count -eq 1) {
            $null = $selected.Add($component[0].key)
        }
        elseif ($normalized -cmatch '^(README|CONTRIBUTING|RELEASES)\.md$|^\.github/skills/|^docs/') {
            continue
        }
        else {
            # Unknown paths are shared until explicitly classified, never silently skipped.
            return @($registry | ForEach-Object key)
        }
    }
    return @($registry | Where-Object { $selected.Contains($_.key) } | ForEach-Object key)
}

Export-ModuleMember -Function Assert-PluginComponentIdentity, Assert-ReleaseSourceCheckout, Assert-ReleaseWorkflowContext, Compare-PluginSemVer, Get-ImpactedPlugins, Get-PluginChangelogSection, Get-PluginRegistry, Get-PluginVersion, Get-PluginVersionBumpErrors, Get-PluginVersionedChanges, Resolve-PluginSelection, Test-PluginSemVer
