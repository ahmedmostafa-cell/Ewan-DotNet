<#
.SYNOPSIS
  Coverage gate (design D17, spec FR-018): 100% line and branch coverage on Ewan.Domain, Ewan.Application
  and the Ewan.API.Compat namespace (own Ewan.* types only; source-generated library types are excluded). Merges every Cobertura file under -ResultsDirectory with ReportGenerator.
  An empty scope passes with a notice; any uncovered line or branch in scope fails and lists the classes.
#>
param(
    [Parameter(Mandatory = $true)][string]$ResultsDirectory,
    [string]$MergedDirectory = "coverage"
)
$ErrorActionPreference = "Stop"

$reports = Get-ChildItem -Path $ResultsDirectory -Recurse -Filter "*.cobertura.xml" | ForEach-Object { $_.FullName }
if (-not $reports) { Write-Error "coverage-gate: no Cobertura files found under '$ResultsDirectory'."; exit 1 }

dotnet tool run reportgenerator "-reports:$($reports -join ';')" "-targetdir:$MergedDirectory" "-reporttypes:Cobertura" | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Error "coverage-gate: reportgenerator failed."; exit 1 }

[xml]$merged = Get-Content (Join-Path $MergedDirectory "Cobertura.xml")
$inScope = @()
foreach ($package in $merged.coverage.packages.package) {
    foreach ($class in $package.classes.class) {
        # Only our own code: source generators (e.g. Mediator) emit types into these assemblies under their own namespaces.
        $ownCode = $class.name -like "Ewan.*"
        $isScoped = $ownCode -and ($package.name -eq "Ewan.Domain" -or $package.name -eq "Ewan.Application" -or $package.name -eq "Ewan.Golden" -or $class.name -like "Ewan.API.Compat*")
        if ($isScoped) {
            # The uncovered lines and partly covered branches, so a CI failure names them (no artifacts are kept).
            $gaps = @($class.lines.line | Where-Object { [int]$_.hits -eq 0 -or ($_.'condition-coverage' -and $_.'condition-coverage' -notmatch '^100') } |
                ForEach-Object { if ($_.'condition-coverage') { "$($_.number) $($_.'condition-coverage')" } else { "$($_.number)" } })
            $inScope += [pscustomobject]@{ Name = $class.name; Line = [double]$class.'line-rate'; Branch = [double]$class.'branch-rate'; Gaps = ($gaps -join '; ') }
        }
    }
}

if ($inScope.Count -eq 0) { Write-Host "coverage-gate: PASS - no classes in the gated scope yet."; exit 0 }

$failing = $inScope | Where-Object { $_.Line -lt 1 -or $_.Branch -lt 1 }
if ($failing) {
    Write-Host "coverage-gate: FAIL - classes below 100% line/branch:"
    $failing | ForEach-Object { Write-Host ("  {0}  line={1:P0} branch={2:P0}  at: {3}" -f $_.Name, $_.Line, $_.Branch, $_.Gaps) }
    exit 1
}
Write-Host "coverage-gate: PASS - $($inScope.Count) class(es) in scope at 100% line and branch."
exit 0
