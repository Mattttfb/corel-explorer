param(
    [switch]$Elevated
)

$ErrorActionPreference = "Stop"
$targetAddon = "C:\Program Files\Corel\CorelDRAW Graphics Suite 2020\Programs64\Addons\CorelExplorer"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    if ($Elevated) {
        throw "Não foi possível obter privilégios de Administrador."
    }
    Write-Host "Solicitando permissão de Administrador (UAC) para remover o addon..." -ForegroundColor Yellow
    $argList = "-NoProfile -ExecutionPolicy Bypass -File `"$($MyInvocation.MyCommand.Path)`" -Elevated"
    $proc = Start-Process -FilePath "powershell.exe" -ArgumentList $argList -Verb RunAs -Wait -PassThru
    exit $proc.ExitCode
}

if (Test-Path $targetAddon) {
    Remove-Item -Path $targetAddon -Recurse -Force
    Write-Host "CorelExplorer removido com sucesso de $targetAddon." -ForegroundColor Green
}
else {
    Write-Host "CorelExplorer não está instalado em $targetAddon." -ForegroundColor Yellow
}

if ($Elevated) {
    Read-Host "Pressione Enter para fechar esta janela"
}
