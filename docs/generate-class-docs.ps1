<#
.SYNOPSIS
  Regenerates the "App Classes Structure" pages of the Astro docs from the C# sources.

.DESCRIPTION
  Builds and runs tools/ClassDocs (Roslyn). It analyses the repositories listed in docs/class-docs.json,
  writes one page per type under src/content/docs/classes, the per-repository indexes under
  tools/ClassDocs/index and the sidebar group src/class-docs-sidebar.json.

  Write the page text as /// comments in the code (<summary>, <serves>, <note>), never in the pages.

.EXAMPLE
  ./docs/generate-class-docs.ps1
  ./docs/generate-class-docs.ps1 -Repo Platform -NoRestore
  ./docs/generate-class-docs.ps1 -Repo Module.Organization -Root 'Module.Organization=../Module.Organization'
  ./docs/generate-class-docs.ps1 -Build      # also builds the Astro site and reports its time and size
#>
param(
    # Only these repositories (names from docs/class-docs.json). Default: all of them.
    [string[]] $Repo = @(),
    # Checkout folders that differ from the config, as Name=path (relative to the Platform repo root).
    [string[]] $Root = @(),
    # Skip 'dotnet restore' of the analysed projects.
    [switch] $NoRestore,
    # Build the Astro site afterwards.
    [switch] $Build
)

$ErrorActionPreference = 'Stop'
$platform = Split-Path $PSScriptRoot -Parent
$toolArgs = @('--config', (Join-Path $PSScriptRoot 'class-docs.json'))
foreach ($r in $Repo) { $toolArgs += @('--repo', $r) }
foreach ($r in $Root) { $toolArgs += @('--root', $r) }
if ($NoRestore) { $toolArgs += '--no-restore' }

Push-Location $platform
try {
    dotnet run --project tools/ClassDocs -c Release -- @toolArgs
    if ($LASTEXITCODE -ne 0) { throw "ClassDocs failed with exit code $LASTEXITCODE" }

    if ($Build) {
        Push-Location 'docs/astro-modular-blazor-docs/curved-chasm'
        try {
            $watch = [Diagnostics.Stopwatch]::StartNew()
            npm run build
            if ($LASTEXITCODE -ne 0) { throw "Astro build failed with exit code $LASTEXITCODE" }
            $watch.Stop()
            $size = (Get-ChildItem dist -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
            $pages = (Get-ChildItem dist/classes -Recurse -Filter index.html -ErrorAction SilentlyContinue).Count
            '{0} class pages; build {1:n0} s; dist {2:n1} MB' -f $pages, $watch.Elapsed.TotalSeconds, $size
        }
        finally { Pop-Location }
    }
}
finally { Pop-Location }
