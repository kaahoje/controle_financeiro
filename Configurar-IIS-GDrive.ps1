# Configura a identidade do Application Pool 'Site_Controle_Financeiro' no IIS
# para 'DESENVOLVEDOR\adail', permitindo acesso ao Google Drive (G:\Meu Drive\MEI).

$ErrorActionPreference = 'Stop'

$currentPrincipal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Elevando privilégios para Administrador...' -ForegroundColor Yellow
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    $psi.Verb = 'RunAs'
    try {
        $proc = [System.Diagnostics.Process]::Start($psi)
        $proc.WaitForExit()
        exit $proc.ExitCode
    } catch {
        Write-Error 'Execução cancelada pelo usuário ou falha na elevação de privilégios.'
        exit 1
    }
}

$appPoolName = 'Site_Controle_Financeiro'
$usuarioWindows = 'DESENVOLVEDOR\adail'
$pastaNotas = 'G:\Meu Drive\MEI\Clientes\WM Tecnologia\Notas'
$appcmd = Join-Path $env:SystemRoot 'System32\inetsrv\appcmd.exe'

if (-not (Test-Path $appcmd)) {
    throw "appcmd.exe não encontrado em: $appcmd"
}

Write-Host "Informe a senha do Windows para '$usuarioWindows':" -ForegroundColor Cyan
$cred = Get-Credential -UserName $usuarioWindows -Message "Digite a senha de $usuarioWindows para configurar o Application Pool '$appPoolName' no IIS."
if (-not $cred) {
    throw 'Operação cancelada pelo usuário.'
}

$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($cred.Password)
try {
    $plainPassword = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
    if ([string]::IsNullOrEmpty($plainPassword)) {
        throw 'A senha não pode estar vazia.'
    }

    & $appcmd set apppool /apppool.name:"$appPoolName" `
        /processModel.identityType:SpecificUser `
        /processModel.userName:"$usuarioWindows" `
        /processModel.password:"$plainPassword" `
        /processModel.loadUserProfile:true

    if ($LASTEXITCODE -ne 0) {
        throw "Falha ao configurar o Application Pool '$appPoolName' (exit $LASTEXITCODE)."
    }
} finally {
    $plainPassword = $null
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
}

Write-Host "Reciclando Application Pool '$appPoolName'..." -ForegroundColor Cyan
& $appcmd recycle apppool /apppool.name:"$appPoolName"

if (Test-Path $pastaNotas) {
    Write-Host "SUCESSO: Application Pool '$appPoolName' configurado como '$usuarioWindows' e pasta acessível: $pastaNotas" -ForegroundColor Green
} else {
    Write-Warning "Application Pool configurado, mas a pasta '$pastaNotas' não foi localizada neste momento. Verifique se o Google Drive está ativo."
}

Write-Host ''
Read-Host 'Pressione Enter para fechar'
