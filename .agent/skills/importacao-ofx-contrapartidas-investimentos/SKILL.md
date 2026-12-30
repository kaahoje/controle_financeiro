---
name: importacao-ofx-contrapartidas-investimentos
description: Regras obrigatórias para importação de extratos OFX no Controle Financeiro (GestorContas.db), incluindo a geração automática de lançamentos de contrapartida nas contas de investimento (ex.: Aplicação RDB em NUBANK - CDB e Compra de criptomoedas em NUBANK - CRIPTO). Use sempre que analisar, organizar ou importar lançamentos de extratos OFX/CSV para o banco de dados.
---

# Importação de Extratos OFX e Contrapartidas de Investimentos

Sempre que analisar ou importar lançamentos de extratos bancários (OFX/CSV) para o banco de dados do Controle Financeiro, siga rigorosamente estas diretrizes.

## 1. Banco de Dados Oficial
- **Caminho:** `C:\Users\adail\OneDrive\Financeiro\Controle financeiro\GestorContas.db` (definido em `GestorContas.Web/appsettings.json`).
- **Não confundir** com o arquivo local `GestorContas.Web/GestorContas.db`, que é apenas um banco de desenvolvimento desatualizado.

## 2. Contas Principais de Referência
Consulte sempre a tabela `Contas` para confirmar IDs e nomes atualizados. Referência atual:

| ContaId | Nome | Uso |
| :---: | :--- | :--- |
| `5` | `NUBANK (PJ)` | Conta corrente MEI |
| `7` | `C6 (ADAILTON)` | Conta corrente C6 PF |
| `8` | `BANESE (SALÁRIO)` | Conta salário |
| `10` | `TESOURO SELIC` | Investimento Tesouro Selic |
| `13` | `NUBANK - CRIPTO` | Investimentos em criptomoedas no Nubank |
| `14` | `NUBANK - CDB` | RDB / CDB / Limite Garantido no Nubank |
| `15` | `C6 - AÇÕES` | Carteira de ações no C6 |
| `16` | `C6 - TESOURO PRÉ-FIXADO` | Tesouro Pré-Fixado no C6 |
| `17` | `C6 - CDB` | CDB no C6 |
| `18` | `Nubank (PF)` | Conta corrente Nubank PF |

## 3. Categorias Principais (`Categorias`)
- `1`: `SALÁRIO`
- `7`: `INVESTIMENTO` (`ParaTransferencia = 1`)
- `12`: `TRANSFERÊNCIA ENTRE CONTAS` (`ParaTransferencia = 1`)
- `20`: `IMPOSTOS`

## 4. Regra Obrigatória: Contrapartidas nas Contas de Investimento
Sempre que houver lançamentos de **aplicação** ou **resgate** em contas correntes (especialmente **Pessoa Física**), **lançar obrigatoriamente a contrapartida** na respectiva conta de investimento, na **mesma data**, com o **mesmo valor** e `CategoriaId = 7` (`INVESTIMENTO`):

| Lançamento na Conta Corrente | Tipo na CC | Conta de Investimento Destino | Tipo na Conta de Investimento |
| :--- | :---: | :--- | :---: |
| `Aplicação RDB` (Nubank) | Saída (`2`) | `NUBANK - CDB` (`ContaId = 14`) | **Entrada (`1`)** |
| `Resgate RDB` (Nubank) | Entrada (`1`) | `NUBANK - CDB` (`ContaId = 14`) | **Saída (`2`)** |
| `Compra de criptomoedas` (Nubank) | Saída (`2`) | `NUBANK - CRIPTO` (`ContaId = 13`) | **Entrada (`1`)** |
| `Venda de criptomoedas` (Nubank) | Entrada (`1`) | `NUBANK - CRIPTO` (`ContaId = 13`) | **Saída (`2`)** |

### Padrão de Descrição da Contrapartida
- `Descricao`: `<Tipo da operação> (Origem: <Nome da Conta Corrente>)` (ex.: `Aplicação RDB (Origem: Nubank PF)`, `Compra de criptomoedas (Origem: Nubank PF)`).
- `DescricaoNoExtrato`: manter o `<MEMO>` original do OFX (ex.: `Aplicação RDB`, `Compra de criptomoedas`).

## 5. Checklist de Conferência Antes e Depois da Importação
1. **Evitar duplicidade:** verificar se já existem lançamentos no banco na mesma conta, data e valor antes de inserir.
2. **Validar saldo:** conferir se `SaldoInicial + SUM(Entradas) - SUM(Saídas)` da conta corrente bate exatamente com o `LEDGERBAL` do OFX. Caso haja diferença residual, informar o usuário antes de ajustar `SaldoInicial`.
3. **Conferir contrapartidas:** garantir que toda aplicação/resgate lançada na conta corrente tenha sua contrapartida correspondente na conta de investimento.
