# Prints the text of a release page: two lines on what Tunero is, the version's section of CHANGELOG.md, and how to get
# it. People reach a release page from a link or a search and have often never heard of the app. release.yml writes the
# draft's notes with it.
#
#   pwsh scripts/release-notes.ps1 -Version 1.8.5
#
# The section is "## 1.8.5" up to the next "## ". A release without one stops here, so "Unreleased" is renamed before
# the tag, not forgotten.
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Changelog = (Join-Path (Split-Path -Parent $PSScriptRoot) "CHANGELOG.md")
)
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)

$lines = @(Get-Content -Encoding utf8 $Changelog)
$start = [Array]::FindIndex($lines, [Predicate[string]]{ param($l) $l -match ('^## ' + [regex]::Escape($Version) + '( |$)') })
if ($start -lt 0) { throw "CHANGELOG.md has no section '## $Version': rename 'Unreleased' to the version before tagging" }
$end = $start + 1
while ($end -lt $lines.Count -and $lines[$end] -notmatch '^## ') { $end++ }
$section = (@($lines | Select-Object -Skip ($start + 1) -First ($end - $start - 1)) -join "`n").Trim()
if (-not $section) { throw "The section '## $Version' of CHANGELOG.md is empty" }

@"
Tunero finds what really costs your games frame rate on Windows 11, fixes what it can and tells you how to fix the rest.
Every change is explained with sources, and every setting it changes is backed up first and can be undone.

$section

### Get it

- Download ``Tunero.exe`` below, or run ``winget install jozuern.Tunero`` (winget gets a new version a little later). The files ``.sha256`` and ``.sig`` are only for checking the download.
- It needs Windows 11 25H2 or newer (x64). Free and open source, in English and German.
- SmartScreen may warn on the first start. More info then names the publisher, Open Source Developer Joshua Zürn; Properties > Digital Signatures shows the same.
- Every tweak and check explained, and answers to common questions: [tunero.dev](https://tunero.dev)
"@ -replace "`r`n", "`n"
