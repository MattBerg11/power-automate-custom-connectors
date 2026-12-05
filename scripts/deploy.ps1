#Requires -Version 7.0
<#
.SYNOPSIS
    Creates or updates this repo's custom connectors in a Power Platform environment.

.DESCRIPTION
    For each connector folder (any top-level folder with apiDefinition.swagger.json):
      - finds the connector in the environment by its title (info.title in the swagger)
      - updates it if it exists, otherwise creates it inside -Solution

    Nothing is saved locally: the environment is the source of truth, so the same
    command works from any machine or from GitHub Actions. That's also why connectors
    have to live in a solution: `pac connector list` only returns solution-aware ones.

    Sign in first: `pac auth create --environment <url>` (the GitHub workflow does this for you).

.EXAMPLE
    ./scripts/deploy.ps1 -Solution MattsToolbox -WhatIf
    Shows what would be created or updated, without changing anything.

.EXAMPLE
    ./scripts/deploy.ps1 -Solution MattsToolbox -Connector data-utilities
    Deploys one connector to the environment of the active pac auth profile.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    # Unique name (not display name) of an existing unmanaged solution. Defaults to $env:PP_SOLUTION.
    [string] $Solution = $env:PP_SOLUTION,

    # Environment URL or ID. Defaults to $env:PP_ENVIRONMENT, then the active pac auth profile.
    [string] $Environment = $env:PP_ENVIRONMENT,

    # Only deploy these connector folders, e.g. data-utilities. Defaults to all of them.
    [string[]] $Connector
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

function Invoke-Pac([string[]] $PacArgs) {
    if ($Environment) { $PacArgs += @('--environment', $Environment) }
    Write-Verbose "pac $($PacArgs -join ' ')"
    $output = & pac @PacArgs 2>&1 | ForEach-Object { "$_" }
    $text = $output -join "`n"
    [pscustomobject]@{
        # pac doesn't always set a non-zero exit code when it prints an error.
        Ok   = ($LASTEXITCODE -eq 0) -and ($text -notmatch '(?m)^\s*Error:')
        Text = $text
    }
}

function Get-PacJson([string[]] $PacArgs) {
    $result = Invoke-Pac ($PacArgs + '--json')
    if (-not $result.Ok) { throw "pac $($PacArgs -join ' ') failed:`n$($result.Text)" }
    # pac can print status lines before the JSON, and prints no JSON at all for an empty list.
    $start = $result.Text.IndexOfAny([char[]]'[{')
    if ($start -lt 0) { return @() }
    return @($result.Text.Substring($start) | ConvertFrom-Json)
}

# --- Preflight -------------------------------------------------------------

if (-not (Get-Command pac -ErrorAction SilentlyContinue)) {
    throw 'pac not found. Install it with: dotnet tool install --global Microsoft.PowerApps.CLI.Tool'
}
if (-not $Solution) {
    throw 'Pass -Solution <unique name> (or set PP_SOLUTION). Connectors must be in a solution so the next deploy can find them.'
}

$folders = @(Get-ChildItem $repoRoot -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName 'apiDefinition.swagger.json') })
if ($Connector) {
    $unknown = @($Connector | Where-Object { $_ -notin $folders.Name })
    if ($unknown) { throw "No connector folder named: $($unknown -join ', '). Found: $($folders.Name -join ', ')" }
    $folders = @($folders | Where-Object Name -in $Connector)
}

$solutionInfo = Get-PacJson @('solution', 'list') | Where-Object { $_.SolutionUniqueName -eq $Solution }
if (-not $solutionInfo) {
    throw "Solution '$Solution' isn't in this environment. Create it once in make.powerapps.com (Solutions > New solution) and pass its unique name, not its display name."
}
if ($solutionInfo.IsManaged) {
    throw "Solution '$Solution' is managed. Use an unmanaged solution in the environment you deploy to."
}

$existing = Get-PacJson @('connector', 'list')

# --- Deploy ----------------------------------------------------------------

$results = foreach ($folder in $folders) {
    $dir = $folder.FullName
    $definition = Join-Path $dir 'apiDefinition.swagger.json'
    $title = (Get-Content $definition -Raw | ConvertFrom-Json).info.title

    $found = @($existing | Where-Object { $_.DisplayName -eq $title })
    if ($found.Count -gt 1) {
        Write-Warning "$($found.Count) connectors are named '$title'. Delete the extras, then deploy again."
        [pscustomobject]@{ Connector = $folder.Name; Action = 'skipped'; Result = 'duplicate name' }
        continue
    }

    $pacArgs = @(
        '--api-definition-file', $definition,
        '--api-properties-file', (Join-Path $dir 'apiProperties.json'),
        '--solution-unique-name', $Solution
    )
    # A connector-specific icon.png wins over the shared one.
    $icon = @((Join-Path $dir 'icon.png'), (Join-Path $repoRoot 'assets/icon.png')) |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($icon) { $pacArgs += @('--icon-file', $icon) }
    $script = Join-Path $dir 'script.csx'
    if (Test-Path $script) { $pacArgs += @('--script-file', $script) }

    if ($found.Count -eq 1) {
        $action = 'update'
        $pacArgs = @('connector', 'update', '--connector-id', "$($found[0].ConnectorId)") + $pacArgs
    }
    else {
        $action = 'create'
        $pacArgs = @('connector', 'create') + $pacArgs
    }

    if (-not $PSCmdlet.ShouldProcess("$title ($($folder.Name))", $action)) {
        [pscustomobject]@{ Connector = $folder.Name; Action = $action; Result = 'what-if' }
        continue
    }

    Write-Host "${action}: $title" -ForegroundColor Cyan
    $result = Invoke-Pac $pacArgs
    Write-Host $result.Text
    [pscustomobject]@{ Connector = $folder.Name; Action = $action; Result = $(if ($result.Ok) { 'ok' } else { 'FAILED' }) }
}

# -Width: without it the table renders blank when output is redirected (CI logs).
$results | Format-Table -AutoSize | Out-String -Width 200 | Write-Host

$failed = @($results | Where-Object Result -in 'FAILED', 'duplicate name')
if ($failed) {
    Write-Host 'If a connector with custom code fails with an internal server error, run the checks: dotnet run --project tests/ConnectorTests' -ForegroundColor Yellow
    exit 1
}
