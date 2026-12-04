# Builds Porchlight models with Blender in the background.
#
#   tools/build-art.ps1                 # every model
#   tools/build-art.ps1 mailbox         # one or more models by script name
#   tools/build-art.ps1 -NoPreviews mailbox
#
# Uses $env:BLENDER if set, otherwise the newest Blender under
# "C:\Program Files\Blender Foundation".
param(
    [switch]$NoPreviews,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Models
)
$ErrorActionPreference = 'Stop'

$blender = $env:BLENDER
if (-not $blender) {
    $root = 'C:\Program Files\Blender Foundation'
    $found = Get-ChildItem $root -Directory -Filter 'Blender *' -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.Name -replace '^Blender ', '') } -Descending |
        ForEach-Object { Join-Path $_.FullName 'blender.exe' } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
    $blender = $found
}
if (-not $blender -or -not (Test-Path $blender)) {
    throw 'Blender not found. Install it or set $env:BLENDER to blender.exe.'
}

$repo = Split-Path -Parent $PSScriptRoot
$script = Join-Path $repo 'art\blender\build.py'
$extra = @()
if ($NoPreviews) { $extra += '--no-previews' }
if ($Models) { $extra += $Models }

& $blender --background --factory-startup --python-exit-code 1 --python $script -- @extra
exit $LASTEXITCODE
