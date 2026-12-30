---
trigger: model_decision
description: Memória técnica da auditoria financeira dos lançamentos (Jan-Out/2026), apuração de custos fixos reais, desvios e geração do relatório PDF para meta de 20% de investimento.
---

# Relatório Executivo em PDF: Análise de Custos Fixos, Desvios e Meta de 20% de Investimento

## 1. Objetivo
Auditar integralmente os lançamentos registrados no banco SQLite do `GestorContas` (`Jan–Out/2026`), apurar o custo fixo e essencial real separado de desvios/emergências/pontos cegos, e gerar um relatório executivo em PDF com plano prático para viabilizar o investimento mensal mínimo de 20% da renda.

## 2. Solicitação original
1. "Analise as contas já lançadas e identifique o custo fixo que tenho. Aluguel, mercado, saúde, combustível, etc. Monte um pdf que aponte os desvios no meio do caminho para identificar onde há gastos desnecessários ou de emergência para que eu tenha uma visão real e apurada do meu custo. O objetivo é me organizar para investir ao menos 20% do que ganho todo mês."
2. "Preciso de um PDF legível com gráficos inclusive."

## 3. Contexto considerado
- Banco SQLite ativo em produção: `C:\Users\adail\OneDrive\Financeiro\Controle financeiro\GestorContas.db` (lido estritamente em modo somente leitura via URI `?mode=ro`, sem nenhuma alteração nos dados).
- Regras de negócio do módulo de diagnóstico: `GestorContas.Web/Services/Diagnostico/DiagnosticoFinanceiroService.cs` (contas com `ConsiderarNoDiagnostico == 1` e exclusão de transferências internas `ParaTransferencia == 1` dos totais operacionais).
- Escopo analisado: 845 lançamentos no banco, sendo 644 saídas operacionais no período `01/01/2026` a `26/10/2026` (totalizando `R$ 58.502,89`), além das tabelas `Contas`, `Categorias` e `Prefeituras`.

## 4. Fontes utilizadas
- `C:\Users\adail\OneDrive\Financeiro\Controle financeiro\GestorContas.db` (tabelas `Contas`, `Categorias`, `Lancamentos`, `Prefeituras`) — leitura somente leitura (`?mode=ro`).
- `GestorContas.Web/appsettings.json` — confirmação do caminho do banco ativo.
- `GestorContas.Web/Services/Diagnostico/DiagnosticoFinanceiroService.cs` — critérios de diagnóstico e filtragem de contas/transferências.
- `GestorContas.Web/Models/Conta.cs`, `Categoria.cs`, `Lancamento.cs`, `Enums/TipoLancamento.cs`.

## 5. Análise realizada
- **Auditoria de Receitas:** Identificado salário fixo Banese (`R$ 3.120,43/mês`, 9 meses lançados + Out e Nov confirmados em `Prefeituras`) e pró-labore/recebimentos PJ no Nubank (`R$ 22.986,71` realizados de Fev–Out após expurgar a duplicata `#892` de `R$ 3.587,57` em `14/10/2026`). Definidas três réguas para a meta de 20%: patamar atual (`R$ 6.708,00/mês` → 20% = `R$ 1.341,60`), média Jun–Out (`R$ 6.403,57/mês` → 20% = `R$ 1.280,71`) e média histórica 10m (`R$ 5.419,10/mês` → 20% = `R$ 1.083,82`).
- **Reclassificação Forense das Saídas (100% reconciliada em `R$ 58.502,89`):**
  - **Fixo Estrutural (`R$ 19.954,45` em 10m | normalizado em dia `R$ 2.040,37/mês`):** Aluguel (`R$ 1.300,00/mês` após remover 7 itens intrusos), Impostos MEI/IR PF/IPTU (`R$ 2.651,04` com `#302` e `#555`; normalizado `R$ 325,00/mês`), Energia EDP (`R$ 2.163,70` em 12 faturas = `R$ 180,31/fatura`), Internet/Telefonia (`R$ 1.615,41` com `#41`/`#115` e sem `#659`; normalizado `R$ 170,98/mês`), Gás/Comgás (`R$ 543,54`; média Comgás `R$ 64,08/mês`). Água não possui lançamentos em 2026.
  - **Variável Essencial (`R$ 20.490,40` em 10m | normalizado carro ativo `R$ 2.085,78/mês`):** Mercado/Alimentação Base (`R$ 14.899,29` em 231 compras = `R$ 1.489,93/mês`, após expurgar `R$ 2.333,99` de PIX Letícia, armarinhos, lanches, gás, psicólogo e saque), Combustível & Mobilidade (`R$ 2.732,62` em 10m; carro ativo `R$ 310,00/mês` combustível+Zona Azul), Saúde & Farmácia (`R$ 2.674,69` = `R$ 267,47/mês`), Educação (`R$ 183,80` = `R$ 18,38/mês`).
  - **Emergências & Pontuais (`R$ 6.839,43`):** Manutenção/conserto do carro (`R$ 3.873,41`, pico de `R$ 2.600` em maio), quitação de empréstimos Pai/Rejane (`R$ 1.750,00`), equipamentos/softwares de trabalho (`R$ 793,26`), manutenção casa (`R$ 309,50`) e insumos trabalho Letícia (`R$ 113,26`).
  - **Evitáveis (`R$ 4.891,90`):** Lazer/festas/presentes (`R$ 1.609,81`, com `R$ 840,61` do aniversário do Yan), compras/armarinhos (`R$ 1.396,71`, incluindo 15 compras no Armarinho Fernando = `R$ 762,36`), vestimenta/cuidados (`R$ 669,90`), Netflix (`R$ 404,10`), lanches/sorvetes em Mercado/Aluguel (`R$ 402,79`), tarifas bancárias (`R$ 371,00` Banese+C6) e PIX não identificado (`R$ 37,59`).
  - **Pontos Cegos & Repasses (`R$ 6.326,71`):** PIX para Letícia sem discriminação (`R$ 3.600,00`), reembolsáveis (`R$ 2.096,71` incluindo Conta `JÚNIOR` de `R$ 896,71` com 4 despesas duplicadas), saques em espécie (`R$ 590,00`) e erro `#659` (`R$ 40,00`).
- **Alertas adicionais identificados:** 4 pares suspeitos de pagamento/lançamento em dobro para Receita Federal somando `R$ 316,97` (`94,99`, `96,04`, `61,65`, `64,29`), acúmulo de 3 faturas de EDP (`R$ 542,32`) e 3 de Comgás (`R$ 189,50`) em outubro, 4 faturas Desktop com multa de `~R$ 2`, par `#347/#348` Vivo (`R$ 43,00`), 15 transferências internas despareadas (`-R$ 582,03`) e passivo de `-R$ 8.100,00` na conta `EMPRÉSTIMO`.

## 6. Decisões tomadas
- Manter o banco de dados e o código da aplicação intactos (análise 100% não destrutiva; todas as correções de dados são recomendadas no relatório para decisão do usuário).
- Redesenhar o relatório para uma edição de alta legibilidade em **12 páginas A4** (`14mm–15mm` de margem, texto `10pt`, tabelas enxutas `8.9pt` com até 6 colunas e sem `overflow: hidden` agressivo) com **9 painéis de gráficos vetoriais SVG** (rosca de macro-distribuição, ranking das 9 rubricas essenciais, cascata/waterfall Realidade vs. Plano 20%, evolução mensal empilhada + linha de renda e teto 80%, picos mensais de emergências vs. provisão, barras de choques pontuais, radar de passivos, evolução mensal e bandeiras de mercado, barras agrupadas Atual vs. Meta, rosca do orçamento 58/22/20 e curva de crescimento patrimonial 0–36m).
- Remover completamente `paint-order="stroke"` dos SVGs (que causava duplicação de glifos no texto do PDF) e validar visualmente todas as 12 páginas renderizadas pelo Chrome headless.
- Manter o script gerador em `scratch/` para não poluir o repositório e entregar apenas o PDF final na raiz do workspace junto da documentação de atividade em `.agent/rules/`.

## 7. Resultado produzido
- `c:\Projetos\Controle Financeiro\Relatorio_Financeiro_Custos_Fixos_Desvios_2026.pdf` — relatório executivo em 12 páginas A4 com alta legibilidade e 9 painéis gráficos vetoriais cobrindo custo fixo e essencial real, linha do tempo mensal dos desvios, emergências e lição do Tesouro Selic, radar de passivos, eficiência no mercado, gastos evitáveis, pontos cegos/alertas fiscais, orçamento 58/22/20, curva patrimonial 0–36 meses e checklist 30-60-90 dias.
- `C:\Users\adail\.gemini\antigravity\brain\f0b030d9-dc58-4c15-9631-f8de2a1058bb\scratch\gerar_relatorio_pdf.py` — script Python reprodutível de auditoria somente leitura e geração do HTML/SVG.

## 8. Regras e critérios consolidados
- Nunca misturar repasses reembolsáveis (conta `JÚNIOR`, Amanda, Dhenny), quitação de dívidas ou despesas pontuais de oficina no cálculo do custo fixo mensal recorrente.
- Para análise de viabilidade de investimento em renda mista (fixo Banese + variável PJ), usar o patamar atual consolidado (`R$ 6.708,00`) em conjunto com a média estabilizada (`R$ 6.403,57`) e o cenário conservador (`R$ 5.420,43`).
- Sempre abrir o SQLite de produção com `?mode=ro` em análises exploratórias para evitar lock/alteração no arquivo sincronizado pelo OneDrive.

## 9. Pendências e próximos passos
**Nenhuma pendência identificada na geração do relatório.** Permanecem como ações sugeridas ao usuário no GestorContas e bancos:
- Verificar os 4 pares suspeitos da RFB (`R$ 316,97`) e a duplicata `#892` (`R$ 3.587,57`);
- Desmarcar `ConsiderarNoDiagnostico` na conta `JÚNIOR` e reclassificar os lançamentos trocados (`#302`, `#659`, `#779`, `#555`, `#67`, `#90`, `#810`, `#578/#579/#581`).

## 10. Observações para continuidade
- Caso o usuário atualize os lançamentos de novembro/dezembro ou corrija as inconsistências apontadas no `GestorContas.db`, basta reexecutar `gerar_relatorio_pdf.py` (atualizando o filtro/título de período se novos meses forem incluídos) e imprimir via Chrome headless para obter uma nova edição do PDF.
