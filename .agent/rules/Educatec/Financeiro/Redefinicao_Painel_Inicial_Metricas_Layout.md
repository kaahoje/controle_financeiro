---
trigger: model_decision
description: Redefinição do painel inicial (Cockpit Executivo), implementação de métricas e teorias financeiras de alto nível, novo layout com sidebar em Obsidian Navy e conformidade sem exposição tecnológica.
---

# Redefinição do Painel Inicial para Cockpit Executivo & Novo Layout

## 1. Objetivo
Redefinir o painel inicial (`Home/Index`) e a estrutura visual global (`_Layout.cshtml` + `site.css`) do `GestorContas.Web` para refletir a complexidade real da vida financeira PF e PJ (MEI/Prefeituras), aplicando métricas, teorias e técnicas consagradas de mercado, com nova paleta de cores, esquema de menus e publicação via `git push`.

## 2. Solicitação original
"Redefina o painel inicial para expor melhor a complexidade da minha vida financeira. Utilize para isso métricas, teorias e técnidas de alto nível no mercado. Inclusive pode alterar também o esquema de menus, cores e layout. Ao final dê push de tudo."

## 3. Contexto considerado
- Aplicação: `GestorContas.Web` (.NET 8, ASP.NET Core MVC, Entity Framework Core + SQLite).
- Regras de negócio pré-existentes preservadas:
  - Contas com `ConsiderarNoDiagnostico == false` (ex.: repasses/terceiros) isoladas do Patrimônio Líquido Próprio e dos totais operacionais.
  - Lançamentos com categoria `ParaTransferencia == true` excluídos de Receitas/Despesas operacionais, sendo usados para apurar aportes em investimentos e desbalanço de transferências.
  - Materialização em memória antes de `.Sum()` em `decimal` por limitação do provedor SQLite no EF Core.
- Restrição obrigatória `ux-sem-exposicao-tecnologica`: proibição de expor nomes de tecnologias, banco de dados ou caminhos físicos na interface.

## 4. Fontes utilizadas
- `GestorContas.Web/Controllers/HomeController.cs`
- `GestorContas.Web/Models/ViewModels/DashboardViewModel.cs`, `ContaSaldoViewModel.cs`, `CategoriaResumoViewModel.cs`
- `GestorContas.Web/Views/Shared/_Layout.cshtml`, `Views/Home/Index.cshtml`
- `GestorContas.Web/wwwroot/css/site.css`, `wwwroot/js/site.js`
- `GestorContas.Web/Program.cs`

## 5. Análise realizada
- O painel anterior apresentava apenas 3 cards simples (Entradas, Saídas, Balanço), lista plana de contas e 3 gráficos básicos, sem distinguir patrimônio próprio de custódia de terceiros, sem separar ativos por liquidez/classe ou passivos, sem análise estatística de desvios ou governança PJ/MEI.
- A barra superior antiga (`db-info-bar`) expunha o caminho completo do arquivo `.db` no servidor, violando a diretriz de UX sem exposição tecnológica.
- Foram modeladas métricas de alto nível: Balanço Patrimonial & Liquidez (Markowitz), Regra 50/30/20 & Grau de Rigidez Orçamentária, Taxa de Poupança vs. Meta de 20% + Aportes em Investimentos, Burn Rate 6M & Runway de Sobrevivência, Curva ABC de Pareto (80/20), Índice Herfindahl-Hirschman (HHI) de concentração de receitas/despesas, Volatilidade Estatística ($\sigma$ / CV%) e Z-Score por categoria, Governança Anual MEI + Working Capital de Prefeituras e Rating Multicritério (`AAA`–`C`) com Radar de 5 dimensões.

## 6. Decisões tomadas
- **Serviço dedicado (`DashboardFinanceiroService`):** centralizar toda a inteligência analítica em `Services/Dashboard/` para manter `HomeController` enxuto e testável.
- **App Shell Executiva:** substituir a navbar horizontal por Sidebar lateral fixa em Obsidian Navy (`#0B1120`) + Offcanvas mobile + Topbar contextual com atalhos rápidos (`Importar Extrato` e `Movimentações`).
- **Conformidade UX:** remover a barra `db-info-bar` e substituir menções a "SQLite" / "Banco de Dados" por "Cópia de Segurança" mantendo o botão `#btnBackupDb` funcional na sidebar.
- **Payload JSON sem `eval()`:** embutir `#dashboardPayloadJson` dentro de `#dashboardContainer` e usar `DOMParser` + `window.renderDashboardCharts()` na troca dinâmica de mês/ano.

## 7. Resultado produzido
- `GestorContas.Web/Models/ViewModels/DashboardViewModel.cs`, `ContaSaldoViewModel.cs`, `CategoriaResumoViewModel.cs` expandidos com os novos blocos executivos.
- `GestorContas.Web/Services/Dashboard/IDashboardFinanceiroService.cs` e `DashboardFinanceiroService.cs`.
- `GestorContas.Web/Controllers/HomeController.cs` e `Program.cs` integrados ao novo serviço.
- `GestorContas.Web/Views/Shared/_Layout.cshtml`, `wwwroot/css/site.css` e `wwwroot/js/site.js` atualizados com o novo App Shell, paleta executiva e textos livres de exposição tecnológica.
- `GestorContas.Web/Views/Home/Index.cshtml` redesenhado como Cockpit Executivo completo.
- `.gitignore` atualizado para ignorar `**.db-shm` e `**.db-wal`.

## 8. Regras e critérios consolidados
- Nunca somar `decimal` diretamente em queries EF Core contra SQLite; materializar com `.AsNoTracking().ToListAsync()` antes.
- Nunca misturar contas `ConsiderarNoDiagnostico == false` no Patrimônio Líquido Próprio.
- Preservar `ux-sem-exposicao-tecnologica` em toda nova tela, toast ou diálogo.

## 9. Pendências e próximos passos
**Nenhuma pendência identificada.**

## 10. Observações para continuidade
- Os gráficos do painel inicial dependem de `#dashboardPayloadJson` e `window.renderDashboardCharts()`; ao adicionar novos gráficos ao `Index.cshtml`, incluir os dados em `DashboardChartsPayloadViewModel` e destruí-los em `destroyCfChart(...)` antes de recriar.
