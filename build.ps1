$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root "src"
$addonDir = Join-Path $root "addon"
$toolsDir = Join-Path $root "tools"
$distRoot = Join-Path $root "dist"
$distAddon = Join-Path $distRoot "CorelExplorer"

$vgCore = "C:\Program Files\Corel\CorelDRAW Graphics Suite 2020\Programs64\Assemblies\Corel.Interop.VGCore.dll"
if (-not (Test-Path $vgCore)) {
    throw "Corel.Interop.VGCore.dll não encontrado em: $vgCore"
}

$cscCandidates = @(
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "Compilador C# (csc.exe) não encontrado."
}

$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$refs = @(
    "$fx\mscorlib.dll",
    "$fx\System.dll",
    "$fx\System.Core.dll",
    "$fx\System.Drawing.dll",
    "$fx\System.IO.Compression.dll",
    "$fx\System.IO.Compression.FileSystem.dll",
    "$fx\System.Runtime.Serialization.dll",
    "$fx\System.Xaml.dll",
    "$fx\System.Xml.dll",
    "$fx\Microsoft.CSharp.dll",
    "$fx\WPF\PresentationCore.dll",
    "$fx\WPF\PresentationFramework.dll",
    "$fx\WPF\WindowsBase.dll"
)

foreach ($r in $refs) {
    if (-not (Test-Path $r)) {
        throw "Assembly de referência ausente: $r"
    }
}

New-Item -ItemType Directory -Force -Path $distAddon | Out-Null

$csFiles = Get-ChildItem -Path $srcDir -Filter "*.cs" -Recurse | ForEach-Object { $_.FullName }
if ($csFiles.Count -eq 0) {
    throw "Nenhum arquivo .cs encontrado em $srcDir"
}

$outDll = Join-Path $distAddon "CorelExplorer.dll"

$dllArgs = @(
    "/nologo",
    "/noconfig",
    "/target:library",
    "/platform:x64",
    "/optimize+",
    "/utf8output",
    "/warn:4",
    "/out:$outDll",
    "/link:$vgCore"
)
foreach ($r in $refs) { $dllArgs += "/reference:$r" }
$dllArgs += $csFiles

Write-Host "Compilando CorelExplorer.dll com $csc ..." -ForegroundColor Cyan
& $csc @dllArgs
if ($LASTEXITCODE -ne 0) {
    throw "Falha na compilação de CorelExplorer.dll (exit code $LASTEXITCODE)"
}

Copy-Item (Join-Path $addonDir "AppUI.xslt") (Join-Path $distAddon "AppUI.xslt") -Force
Copy-Item (Join-Path $addonDir "UserUI.xslt") (Join-Path $distAddon "UserUI.xslt") -Force
Copy-Item (Join-Path $addonDir "CorelDRW.addon") (Join-Path $distAddon "CorelDRW.addon") -Force

$outExe = Join-Path $distRoot "StandalonePreview.exe"
$exeArgs = @(
    "/nologo",
    "/noconfig",
    "/target:exe",
    "/platform:x64",
    "/optimize+",
    "/utf8output",
    "/warn:4",
    "/out:$outExe",
    "/reference:$outDll"
)
foreach ($r in $refs) { $exeArgs += "/reference:$r" }
$exeArgs += (Join-Path $toolsDir "StandaloneRunner.cs")

Write-Host "Compilando StandalonePreview.exe ..." -ForegroundColor Cyan
& $csc @exeArgs
if ($LASTEXITCODE -ne 0) {
    throw "Falha na compilação de StandalonePreview.exe (exit code $LASTEXITCODE)"
}

Write-Host ""
Write-Host "Build concluído com sucesso!" -ForegroundColor Green
Write-Host "  Addon : $distAddon"
Write-Host "  Preview: $outExe"
