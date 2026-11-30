param(
    [switch]$Elevated
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distAddon = Join-Path $root "dist\CorelExplorer"
$targetAddon = "C:\Program Files\Corel\CorelDRAW Graphics Suite 2020\Programs64\Addons\CorelExplorer"

# Build first if dist is missing
if (-not (Test-Path (Join-Path $distAddon "CorelExplorer.dll"))) {
    & (Join-Path $root "build.ps1")
}

# Check if CorelDRAW is currently running
$running = Get-Process -Name "CorelDRW" -ErrorAction SilentlyContinue
if ($running) {
    Write-Warning "O CorelDRAW está aberto no momento. Feche o CorelDRAW antes de continuar ou os arquivos podem ficar bloqueados."
    if (-not $Elevated) {
        Read-Host "Feche o CorelDRAW e pressione Enter para tentar instalar (ou Ctrl+C para cancelar)"
    }
}

# Elevate via UAC if not running as Administrator
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    if ($Elevated) {
        throw "Não foi possível obter privilégios de Administrador."
    }
    Write-Host "Solicitando permissão de Administrador (UAC) para instalar em Program Files..." -ForegroundColor Yellow
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$($MyInvocation.MyCommand.Path)`" -Elevated"
    $proc = Start-Process -FilePath "powershell.exe" -ArgumentList $argList -Verb RunAs -Wait -PassThru
    exit $proc.ExitCode
}

if (-not (Test-Path $targetAddon)) {
    New-Item -ItemType Directory -Force -Path $targetAddon | Out-Null
}

Copy-Item (Join-Path $distAddon "*") $targetAddon -Force

Write-Host ""
Write-Host "CorelExplorer instalado com sucesso em:" -ForegroundColor Green
Write-Host "  $targetAddon"
Write-Host ""
Write-Host "Como abrir no CorelDRAW 2020:" -ForegroundColor Cyan
Write-Host "  1. Abra o CorelDRAW 2020"
Write-Host "  2. Vá em: Janela > Janelas de encaixe > Explorador de Arquivos"
Write-Host "     (em inglês: Window > Dockers > Explorador de Arquivos)"
if ($Elevated) {
    Write-Host ""
    Read-Host "Pressione Enter para fechar esta janela"
}
