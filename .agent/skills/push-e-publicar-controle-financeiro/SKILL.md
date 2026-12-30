---
name: push-e-publicar-controle-financeiro
description: Obriga o modelo de IA a compilar, publicar em C:\Site\Controle_Financeiro (com app_offline.htm e robocopy), fazer git commit e git push ao final de cada iteração concluída que altere código do Controle Financeiro (GestorContas.Web). Use SEMPRE após qualquer edição, correção ou nova funcionalidade no projeto.
---

# Push e Publicação Automática — Controle Financeiro

Sempre que concluir qualquer alteração de código, view, configuração ou recurso em `GestorContas.Web`, execute **obrigatoriamente** este fluxo completo antes de encerrar a resposta ao usuário.

## 1. Compilar e Gerar Pacote de Publicação (`Release` / `FolderProfile`)
```powershell
dotnet publish GestorContas.Web\GestorContas.Web.csproj -c Release -p:PublishProfile=FolderProfile --no-restore
```
- Confirmar saída com `0 Erro(s)`. Se houver erro de compilação, corrigir antes de prosseguir.

## 2. Publicar em `C:\Site\Controle_Financeiro`
Usar `app_offline.htm` temporariamente para liberar travas de DLL no IIS, copiar os arquivos publicados via `robocopy` e remover `app_offline.htm` no bloco `finally`:

```powershell
$src = 'C:\Projetos\Controle Financeiro\GestorContas.Web\bin\Release\net8.0\win-x64\publish'
$dst = 'C:\Site\Controle_Financeiro'
$offline = Join-Path $dst 'app_offline.htm'
try {
    'Atualizando...' | Set-Content -Path $offline -Encoding UTF8
    Start-Sleep -Seconds 2
    robocopy $src $dst /E /R:3 /W:2 /NP /NFL /NDL /XD NotasMei /XF app_offline.htm Sincronizar-NotasMei-GDrive.ps1 Sincronizar-NotasMei-GDrive.vbs | Out-Null
    Write-Output "ROBOCOPY_EXIT=$LASTEXITCODE"
} finally {
    if (Test-Path $offline) { Remove-Item $offline -Force }
}
Get-Item (Join-Path $dst 'GestorContas.Web.dll') | Select-Object FullName, LastWriteTime, Length
```
- Códigos de saída do `robocopy` entre `0` e `7` indicam sucesso (códigos `>= 8` indicam erro).

## 3. Commit e Push no Repositório Remoto
```powershell
git status -s
git add <arquivos_alterados>
git commit -m "<mensagem clara em português>"
git push
```
- Nunca fazer commit de arquivos sensíveis, bancos `.db` ou pastas temporárias (`bin/`, `obj/`).
- Informar ao usuário o hash do commit e a confirmação da publicação em `C:\Site\Controle_Financeiro`.
