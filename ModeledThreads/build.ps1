# Builds ModeledThreads.dll with the C# compiler included in Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
# The oldest interop present is used, so one build loads in every newer Inventor.
$interop = Get-ChildItem 'C:\Program Files\Autodesk\Inventor 20*\Bin\Public Assemblies' -Recurse -Filter Autodesk.Inventor.Interop.dll |
    Sort-Object { [Reflection.AssemblyName]::GetAssemblyName($_.FullName).Version } | Select-Object -First 1
if (-not $interop) { throw 'Autodesk Inventor was not found under C:\Program Files\Autodesk.' }
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$src = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object FullName
& $csc /nologo /target:library /platform:anycpu /optimize+ "/out:$out\ModeledThreads.dll" "/r:$($interop.FullName)" /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $src
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item (Join-Path $PSScriptRoot 'ModeledThreads.addin') $out -Force
"Built $out\ModeledThreads.dll"
