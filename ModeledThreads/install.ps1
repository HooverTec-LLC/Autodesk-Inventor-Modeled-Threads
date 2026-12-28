# Installs (or with -Uninstall removes) the add-in for the current user. Restart Inventor afterwards.
param([string[]]$Version = @('2027'), [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
foreach ($v in $Version) {
    $addins = Join-Path $env:APPDATA "Autodesk\Inventor $v\Addins"
    $dir = Join-Path $addins 'ModeledThreads'
    $manifest = Join-Path $addins 'ModeledThreads.addin'
    if ($Uninstall) {
        foreach ($f in $manifest, "$dir\ModeledThreads.dll") { if (Test-Path $f) { Remove-Item $f } }
        if ((Test-Path $dir) -and -not (Get-ChildItem $dir)) { Remove-Item $dir }
        "Removed from Inventor $v"; continue
    }
    if (-not (Test-Path (Join-Path $env:APPDATA "Autodesk\Inventor $v"))) { "Inventor $v has not been run by this user, skipped"; continue }
    New-Item -ItemType Directory -Force $dir | Out-Null
    try { Copy-Item "$PSScriptRoot\bin\ModeledThreads.dll" $dir -Force }
    catch [System.IO.IOException] { throw "Inventor $v is still running and is using the add-in. Close Inventor and run this again. Nothing was changed." }
    Copy-Item "$PSScriptRoot\bin\ModeledThreads.addin" $manifest -Force
    "Installed for Inventor $v in $addins"
}
