---
trigger: model_decision
description: Documentação técnica da análise das obrigações do MEI, implementação da tela dedicada /Mei (Relatório Mensal, formulários fiscais, calendário e checklist mensal) e restauração da tela /Prefeituras.
---

# Obrigações do MEI em Tela Dedicada (/Mei) e Restauração de /Prefeituras

## 1. Objetivo
Analisar todas as obrigações legais e operacionais do Microempreendedor Individual (MEI) e disponibilizar uma tela dedicada (`/Mei`) com os formulários fiscais (iniciando pelo Relatório Mensal das Receitas Brutas), calendário mensal interativo e checklist mensal ("Feito" vs "Falta"), mantendo a tela de Recebimentos das Prefeituras (`/Prefeituras`) limpa e restaurada ao seu formato original.

## 2. Solicitação original
- Solicitação 1: "Analise todas as obrigações do MEI e implemente os formulários e um calendário na tela de recebimentos das prefeituras com um checklist mensal permitindo marcar o que foi feito e o que falta. Comece pelo relatório de faturamento do MEI e avançe no que mais precisar"
- Solicitação 2: "publique no iis local as mudanças em "Site_Controle_Financeiro""
- Solicitação 3: "Ficou muito confuso... Tire a tela da prefeitura e crie outra especificamente para isso do MEI e depois volte como estava a tela da prefeitura."

## 3. Contexto considerado
- Aplicação: `GestorContas.Web` (.NET 8 + ASP.NET Core MVC + Entity Framework Core + SQLite)
- Módulos envolvidos: `Prefeituras` (`/Prefeituras`) e `MEI` (`/Mei`)
- Site IIS local: `Site_Controle_Financeiro` em `c:\Site\Controle_Financeiro` (`http://localhost:8081/`)

## 4. Fontes utilizadas
- Legislação e normas vigentes do MEI (Anexo X da Resolução CGSN nº 140/2018, valores DAS 2026 com base no salário mínimo de R$ 1.621,00, teto anual de R$ 81.000,00, DASN-SIMEI até 31/05, NFS-e para PJ/Órgãos Públicos, DTE/DTE-SN e DET Trabalhista).
- `GestorContas.Web/Controllers/PrefeiturasController.cs` e `Controllers/MeiController.cs`
- `GestorContas.Web/Services/Mei/MeiObrigacoesService.cs`
- `GestorContas.Web/Data/AppDbContext.cs` e `Program.cs`
- `GestorContas.Web/Views/Shared/_Layout.cshtml`

## 5. Análise realizada
- Inicialmente o painel MEI foi embutido em `/Prefeituras`, o que deixou a tela de Recebimentos das Prefeituras sobrecarregada.
- Conforme solicitado pelo usuário, toda a interface de obrigações do MEI foi extraída para um módulo próprio (`/Mei` via `MeiController` e `Views/Mei/`) com organização limpa em 3 cards resumidos + 2 abas (`Calendário e Checklist` e `Formulários e Obrigações`), mantendo a leitura automática dos recebimentos da tabela `Prefeituras` para compor o faturamento e o controle de NFS-e.
- A tela `/Prefeituras` foi restaurada ao seu layout e comportamento originais, preservando silenciosamente no backend os metadados fiscais de `Prefeitura` durante edições e replicações para não perder marcações feitas na tela `/Mei`.

## 6. Decisões tomadas
- **Separação de módulos (`/Mei` vs `/Prefeituras`):** criar `MeiController` e `Views/Mei/` com item dedicado `MEI` no menu superior (`_Layout.cshtml`), mantendo `/Prefeituras` exclusivamente para lançamentos de recebimentos e pagamentos das prefeituras.
- **Preservação silenciosa de metadados em `PrefeiturasController`:** em `Edit` e `Replicate`, preservar `ConsiderarNoFaturamentoMei`, `NotaFiscalEmitida`, `NumeroNotaFiscal`, `DataEmissaoNota`, `RecebidoEfetivamente` e `DataRecebimentoEfetivo` sem exibi-los na tela de Prefeituras.
- **Migração idempotente no `Program.cs`:** criação das 6 tabelas MEI (`MeiConfiguracoes`, `MeiRelatoriosMensais`, `MeiDasMensais`, `MeiDeclaracoesAnuais`, `MeiCertidoesRegularidade`, `MeiChecklistItensMensais`) e colunas extras em `Prefeituras` de forma não destrutiva, mantendo a verificação da coluna `ConsiderarNoDiagnostico` em `Contas`.
- **Compatibilidade SQLite + EF Core & `money-mask`:** materialização em memória/cast `double` em somas `decimal` e formatação `.ToString("N2")` em inputs `.money-mask`.

## 7. Resultado produzido

### Arquivos criados
- `GestorContas.Web/Controllers/MeiController.cs`
- `GestorContas.Web/Models/Mei/MeiEntities.cs`
- `GestorContas.Web/Models/ViewModels/MeiViewModels.cs`
- `GestorContas.Web/Services/Mei/IMeiObrigacoesService.cs`
- `GestorContas.Web/Services/Mei/MeiObrigacoesService.cs`
- `GestorContas.Web/Views/Mei/Index.cshtml`
- `GestorContas.Web/Views/Mei/_ConteudoMei.cshtml`
- `GestorContas.Web/Views/Mei/RelatorioMei.cshtml`
- `GestorContas.Web/Views/Mei/ImprimirRelatorioMei.cshtml`
- `GestorContas.Web/Views/Mei/DasMei.cshtml`
- `GestorContas.Web/Views/Mei/NotasFiscaisMes.cshtml`
- `GestorContas.Web/Views/Mei/DeclaracaoAnualMei.cshtml`
- `GestorContas.Web/Views/Mei/ResumoAnualMei.cshtml`
- `GestorContas.Web/Views/Mei/CertidoesMei.cshtml`
- `GestorContas.Web/Views/Mei/ConfigurarMei.cshtml`

### Arquivos alterados / restaurados
- `GestorContas.Web/Views/Prefeituras/Index.cshtml`, `_GridPrefeituras.cshtml`, `Create.cshtml`, `Edit.cshtml` — restaurados ao estado original via `git checkout`.
- `GestorContas.Web/Controllers/PrefeiturasController.cs` — restaurado sem ações/painéis MEI, preservando metadados fiscais em `Create`/`Edit`/`Replicate`.
- `GestorContas.Web/Views/Shared/_Layout.cshtml` — adicionado link `MEI` (`/Mei`) no menu de navegação.
- `GestorContas.Web/Models/Prefeitura.cs`, `Data/AppDbContext.cs`, `Program.cs`, `wwwroot/css/site.css`.
- Publicação no IIS local (`c:\Site\Controle_Financeiro`, `http://localhost:8081/`) realizada após backup preventivo (`GestorContas_20261203_234059.db`).

## 8. Regras e critérios consolidados
- Manter `/Prefeituras` focada apenas em recebimentos/pagamentos municipais e concentrar toda a rotina fiscal do MEI em `/Mei`.
- Manter valores iniciais de inputs `.money-mask` formatados com `.ToString("N2")`.
- Manter uso de `double` ou materialização em memória ao somar colunas `decimal` no SQLite.

## 9. Pendências e próximos passos
**Nenhuma pendência identificada.**

## 10. Observações para continuidade
- A aplicação publicada no IIS local (`http://localhost:8081/`) foi validada com status `200 OK` em `/Prefeituras` (limpa, sem elementos MEI) e em todas as rotas `/Mei`, `/Mei/RelatorioMei`, `/Mei/DasMei`, `/Mei/NotasFiscaisMes`, `/Mei/CertidoesMei`, `/Mei/DeclaracaoAnualMei`, `/Mei/ResumoAnualMei` e `/Mei/ConfigurarMei`.
