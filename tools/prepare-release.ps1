param(
    [Parameter(Position = 0)]
    [string] $Version
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

function Invoke-Checked {
    param(
        [Parameter(Mandatory = $true)] [string] $FilePath,
        [Parameter(Mandatory = $true)] [string[]] $ArgumentList
    )

    & $FilePath @ArgumentList
    if ($LASTEXITCODE -ne 0) {
        throw "Command failed with exit code ${LASTEXITCODE}: $FilePath $($ArgumentList -join ' ')"
    }
}

function Update-TextFile {
    param(
        [Parameter(Mandatory = $true)] [string] $Path,
        [Parameter(Mandatory = $true)] [scriptblock] $Transform
    )

    $fullPath = Join-Path $repoRoot $Path
    $text = [System.IO.File]::ReadAllText($fullPath)
    $updated = & $Transform $text
    if ($updated -ceq $text) {
        throw "No update was made to $Path. Its expected current-version text may have changed."
    }

    $utf8WithoutBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($fullPath, $updated, $utf8WithoutBom)
}

$appProject = Join-Path $repoRoot 'src/PlayState.App/PlayState.App.csproj'
$appProjectText = [System.IO.File]::ReadAllText($appProject)
$currentMatch = [regex]::Match($appProjectText, '<Version>(\d+\.\d+\.\d+)</Version>')
if (-not $currentMatch.Success) {
    throw 'Could not read the current app version from src/PlayState.App/PlayState.App.csproj.'
}

$currentVersion = [version] $currentMatch.Groups[1].Value
if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = '{0}.{1}.{2}' -f $currentVersion.Major, $currentVersion.Minor, ($currentVersion.Build + 1)
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Version must use x.y.z format, for example 0.2.2. Received: $Version"
}
if ([version] $Version -le $currentVersion) {
    throw "New version $Version must be greater than the current version $currentVersion."
}

$tag = "v$Version"
$today = Get-Date -Format 'yyyy-MM-dd'
$appVersionPattern = '(?m)(<Version>)\d+\.\d+\.\d+(</Version>)'
$installerVersionPattern = '(?m)(#define AppVersion ")\d+\.\d+\.\d+(")'

Update-TextFile 'src/PlayState.App/PlayState.App.csproj' {
    param($text)
    $next = [regex]::Replace($text, $appVersionPattern, [System.Text.RegularExpressions.MatchEvaluator] {
        param($match)
        $match.Groups[1].Value + $Version + $match.Groups[2].Value
    })
    if ($next -ceq $text) { throw 'App project version was not updated.' }
    $next
}
Update-TextFile 'src/PlayState.Core/PlayState.Core.csproj' {
    param($text)
    $next = [regex]::Replace($text, $appVersionPattern, [System.Text.RegularExpressions.MatchEvaluator] {
        param($match)
        $match.Groups[1].Value + $Version + $match.Groups[2].Value
    })
    if ($next -ceq $text) { throw 'Core project version was not updated.' }
    $next
}
Update-TextFile 'installer/PlayState.iss' {
    param($text)
    $next = [regex]::Replace($text, $installerVersionPattern, [System.Text.RegularExpressions.MatchEvaluator] {
        param($match)
        $match.Groups[1].Value + $Version + $match.Groups[2].Value
    })
    if ($next -ceq $text) { throw 'Installer default version was not updated.' }
    $next
}
Update-TextFile 'README.md' {
    param($text)
    $next = [regex]::Replace($text, 'PlayState Setup v\d+\.\d+\.\d+', "PlayState Setup v$Version")
    $next = [regex]::Replace($next, '(releases/tag/)v\d+\.\d+\.\d+', "`${1}$tag")
    $next = [regex]::Replace($next, 'PlayState-Setup-\d+\.\d+\.\d+-win-x64\.exe', "PlayState-Setup-$Version-win-x64.exe")
    if ($next -ceq $text) { throw 'README release download references were not updated.' }
    $next
}
Update-TextFile 'docs/README.md' {
    param($text)
    $next = [regex]::Replace($text, '(?m)^Current version: \*\*\d+\.\d+\.\d+\*\*\.', "Current version: **$Version**.")
    if ($next -ceq $text) { throw 'Documentation index current version was not updated.' }
    $next
}
Update-TextFile 'dev/demo/PRESENTATION.md' {
    param($text)
    $next = $text.Replace($currentVersion.ToString(), $Version)
    if ($next -ceq $text) { throw 'Demo presentation current version references were not updated.' }
    $next
}
Update-TextFile 'dev/portfolio-entry.md' {
    param($text)
    $releaseLinksMatch = [regex]::Match($text, 'v0\.1\.0/v0\.1\.1(?:/v\d+\.\d+\.\d+)+')
    if (-not $releaseLinksMatch.Success) { throw 'Could not find the portfolio release-link evidence list.' }
    $releaseLinks = $releaseLinksMatch.Value
    $next = $text.Replace($releaseLinks, '__PLAYSTATE_RELEASE_LINKS__')
    $next = $next.Replace($currentVersion.ToString(), $Version)
    $next = $next.Replace('__PLAYSTATE_RELEASE_LINKS__', "$releaseLinks/v$Version")
    if ($next -ceq $text) { throw 'Portfolio entry version references were not updated.' }
    $next
}
Update-TextFile 'docs/deployment.md' {
    param($text)
    $next = [regex]::Replace($text, '(/DAppVersion=)\d+\.\d+\.\d+', "`${1}$Version")
    $next = [regex]::Replace($next, '(AppVersion` defaults to `)\d+\.\d+\.\d+(` in)', "`${1}$Version`${2}")
    $next = [regex]::Replace($next, '(PlayState-Setup-)\d+\.\d+\.\d+(-win-x64\.exe)', "`${1}$Version`${2}")
    $releaseLine = "- The [$tag release](https://github.com/Omar-Khaled-57/PlayState/releases/tag/$tag) ships the self-contained x64 installer built from version $Version.`n"
    $latestReleasePattern = '(?m)(- The \[v\d+\.\d+\.\d+ release\].*\r?\n)(- The installer is unsigned)'
    $next = [regex]::Replace($next, $latestReleasePattern, ('$1' + $releaseLine + '$2'), 1)
    if ($next -ceq $text) { throw 'Deployment documentation references were not updated.' }
    $next
}
Update-TextFile 'docs/changelog.md' {
    param($text)
    $unreleasedPattern = '(?s)^# Changelog\r?\n\r?\n## Unreleased\r?\n.*?(?=\r?\n## v\d+\.\d+\.\d+|\z)'
    $unreleased = [regex]::Match($text, $unreleasedPattern)
    if (-not $unreleased.Success) { throw 'Could not find the Unreleased section in docs/changelog.md.' }
    $existing = $unreleased.Value -replace '(?s)^# Changelog\r?\n\r?\n## Unreleased\r?\n', ''
    if ([string]::IsNullOrWhiteSpace($existing) -or $existing.Trim() -eq '_Nothing yet._') {
        $notes = '- Add release notes before publishing this release.'
    } else {
        $notes = $existing.Trim()
    }
    $replacement = "# Changelog`n`n## Unreleased`n`n_Nothing yet._`n`n## $tag - $today`n`n$notes"
    $next = [regex]::Replace($text, $unreleasedPattern, [System.Text.RegularExpressions.MatchEvaluator] { param($match) $replacement }, 1)
    if ($next -ceq $text) { throw 'Changelog release section was not created.' }
    $next
}

Write-Host "Prepared release $tag. Running tests and creating the release installer..."
Invoke-Checked 'dotnet' @('test', 'PlayState.slnx', '-c', 'Release')
Invoke-Checked 'dotnet' @('publish', 'src/PlayState.App/PlayState.App.csproj', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-o', 'artifacts/publish/win-x64')

$iscc = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
if (-not $iscc) {
    $defaultIscc = Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe'
    if (Test-Path $defaultIscc) { $isccPath = $defaultIscc }
    else { throw 'ISCC.exe was not found. Install Inno Setup 6 or add ISCC.exe to PATH.' }
} else {
    $isccPath = $iscc.Source
}
Invoke-Checked $isccPath @("/DAppVersion=$Version", 'installer/PlayState.iss')

Write-Host ''
Write-Host "Release files are prepared. Review the changelog and diff, then commit and publish with:"
Write-Host "  git add README.md docs/README.md docs/changelog.md docs/deployment.md dev/demo/PRESENTATION.md dev/portfolio-entry.md installer/PlayState.iss src/PlayState.App/PlayState.App.csproj src/PlayState.Core/PlayState.Core.csproj tools/prepare-release.ps1"
Write-Host "  git commit -m `"Release $tag`""
Write-Host "  git tag $tag"
Write-Host '  git push origin HEAD --tags'
Write-Host "  gh release create $tag artifacts/installer/PlayState-Setup-$Version-win-x64.exe --title `"PlayState $tag`" --generate-notes"
