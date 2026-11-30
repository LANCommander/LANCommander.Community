[CmdletBinding()]
param(
    # Commit or ref the change is compared against (for pull requests, the base branch SHA).
    [Parameter(Mandatory)][string] $BaseRef,
    [string] $HeadRef = 'HEAD'
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'PluginRelease.psm1') -Force
$repositoryRoot = Split-Path $PSScriptRoot -Parent

Push-Location $repositoryRoot
try {
    $mergeBase = (git merge-base $BaseRef $HeadRef)
    if ($LASTEXITCODE -ne 0 -or -not $mergeBase) {
        throw "Could not find a merge base between '$BaseRef' and '$HeadRef'. Fetch full history (fetch-depth: 0)."
    }
    $mergeBase = $mergeBase.Trim()

    $changedFiles = @(git -c core.quotepath=off diff --name-only --no-renames $mergeBase $HeadRef)
    if ($LASTEXITCODE -ne 0) { throw 'Could not list changed files.' }

    function Get-FileAtRef {
        param([string] $Ref, [string] $Path)
        $content = git show "${Ref}:$Path" 2>$null
        if ($LASTEXITCODE -ne 0) { $global:LASTEXITCODE = 0; return $null }
        return ($content -join "`n")
    }

    $errors = [System.Collections.Generic.List[string]]::new()
    foreach ($plugin in @(Get-PluginRegistry)) {
        $changelogPath = $plugin.versionFile -replace 'version\.txt$', 'CHANGELOG.md'
        $baseVersion = Get-FileAtRef $mergeBase $plugin.versionFile
        $headVersion = Get-FileAtRef $HeadRef $plugin.versionFile
        $changelog = Get-FileAtRef $HeadRef $changelogPath

        $pluginErrors = @(Get-PluginVersionBumpErrors -Plugin $plugin -ChangedFiles $changedFiles `
            -BaseVersion ($baseVersion ? $baseVersion.Trim() : $null) `
            -HeadVersion ($headVersion ? $headVersion.Trim() : $null) `
            -Changelog $changelog)
        foreach ($message in $pluginErrors) { $errors.Add($message) }

        if (@(Get-PluginVersionedChanges -Plugin $plugin -ChangedFiles $changedFiles).Count -gt 0 -and $pluginErrors.Count -eq 0) {
            Write-Output "$($plugin.key): changed, version $($baseVersion ? $baseVersion.Trim() : '(new)') -> $($headVersion.Trim()) with changelog entry."
        }
    }

    if ($errors.Count -gt 0) {
        foreach ($message in $errors) {
            if ($env:GITHUB_ACTIONS -eq 'true') { Write-Output "::error::$message" } else { Write-Warning $message }
        }
        throw "$($errors.Count) plugin version/changelog requirement(s) failed."
    }
    Write-Output 'Plugin version bump check passed.'
}
finally {
    Pop-Location
}
