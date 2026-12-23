(function (global) {
    const PDFJS_CDN = 'https://cdnjs.cloudflare.com/ajax/libs/pdf.js/3.11.174/pdf.min.js';
    const PDFJS_WORKER_CDN = 'https://cdnjs.cloudflare.com/ajax/libs/pdf.js/3.11.174/pdf.worker.min.js';

    const MESES_PT = {
        'janeiro': 1, 'fevereiro': 2, 'março': 3, 'marco': 3, 'abril': 4,
        'maio': 5, 'junho': 6, 'julho': 7, 'agosto': 8, 'setembro': 9,
        'outubro': 10, 'novembro': 11, 'dezembro': 12
    };

    const TIPOS_C6 = [
        'Entrada PIX',
        'Saída PIX',
        'Saida PIX',
        'Devolução PIX',
        'Devolucao PIX',
        'Débito de Cartão',
        'Debito de Cartao',
        'Crédito de Cartão',
        'Credito de Cartao',
        'Outros gastos',
        'Outras entradas',
        'Outras saídas',
        'Outras saidas',
        'Pagamento de boleto',
        'Transferência',
        'Transferencia',
        'Entradas',
        'Saídas',
        'Saidas'
    ];

    function carregarPdfJs() {
        return new Promise((resolve, reject) => {
            if (global.pdfjsLib) {
                global.pdfjsLib.GlobalWorkerOptions.workerSrc = PDFJS_WORKER_CDN;
                resolve(global.pdfjsLib);
                return;
            }

            const script = document.createElement('script');
            script.src = PDFJS_CDN;
            script.onload = () => {
                if (!global.pdfjsLib) {
                    reject(new Error('Falha ao inicializar biblioteca PDF.js.'));
                    return;
                }
                global.pdfjsLib.GlobalWorkerOptions.workerSrc = PDFJS_WORKER_CDN;
                resolve(global.pdfjsLib);
            };
            script.onerror = () => reject(new Error('Não foi possível carregar o leitor de PDF (verifique a conexão com a internet).'));
            document.head.appendChild(script);
        });
    }

    async function abrirDocumentoPdf(pdfjsLib, arrayBuffer) {
        const bytes = new Uint8Array(arrayBuffer);
        let password = undefined;

        while (true) {
            try {
                const loadingTask = pdfjsLib.getDocument({
                    data: bytes.slice(),
                    password: password
                });
                return await loadingTask.promise;
            } catch (err) {
                if (err && err.name === 'PasswordException') {
                    const isIncorrect = err.code === 2;
                    const result = await Swal.fire({
                        title: 'PDF Protegido por Senha',
                        text: isIncorrect
                            ? 'Senha incorreta. Informe a senha do extrato PDF do C6 Bank (geralmente os primeiros dígitos do CPF):'
                            : 'Este extrato PDF possui senha. Digite a senha para extrair os lançamentos:',
                        input: 'password',
                        inputPlaceholder: 'Digite a senha do PDF',
                        showCancelButton: true,
                        confirmButtonText: 'Desbloquear',
                        cancelButtonText: 'Cancelar'
                    });

                    if (!result.isConfirmed || !result.value) {
                        throw new Error('Operação cancelada pelo usuário.');
                    }

                    password = result.value;
                } else {
                    throw err;
                }
            }
        }
    }

    function agruparItensPorLinha(items) {
        const linhas = [];
        const toleranciaY = 3.0;

        for (const item of items) {
            const texto = (item.str || '').trim();
            if (!texto) continue;

            const x = item.transform[4];
            const y = item.transform[5];

            let linha = linhas.find(l => Math.abs(l.y - y) <= toleranciaY);
            if (!linha) {
                linha = { y, partes: [] };
                linhas.push(linha);
            }
            linha.partes.push({ x, texto });
        }

        // Ordena de cima para baixo (y decrescente) e da esquerda para a direita (x crescente)
        linhas.sort((a, b) => b.y - a.y);
        return linhas.map(l => {
            l.partes.sort((a, b) => a.x - b.x);
            return l.partes.map(p => p.texto).join(' ').replace(/\s{2,}/g, ' ').trim();
        });
    }

    function removerPrefixoTipoC6(texto) {
        for (const tipo of TIPOS_C6) {
            const regex = new RegExp('^' + tipo.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '\\b\\s*', 'i');
            if (regex.test(texto)) {
                const resto = texto.replace(regex, '').trim();
                return resto || tipo;
            }
        }
        return texto.trim();
    }

    function ehLinhaIgnorada(linha) {
        return (
            /^Saldo\s+cont[áa]bil\s+do\s+dia/i.test(linha) ||
            /^Data\s+(da\s+transa[çc][ãa]o|de\s+processamento)/i.test(linha) ||
            /^(da\s+transa[çc][ãa]o|de\s+processamento)\b/i.test(linha) ||
            /^Tipo\s+Descri[çc][ãa]o\s+Valor/i.test(linha) ||
            /^\d+\/\d+\s+C6\s+Bank/i.test(linha) ||
            /^C6\s+Bank\s*[•\-]/i.test(linha) ||
            /^Informa[çc][õo]es\s+sujeitas/i.test(linha) ||
            /^Extrato\s+da\s+conta/i.test(linha) ||
            /^Ag[êe]ncia:/i.test(linha) ||
            /^Exportado\s+em/i.test(linha) ||
            /^Per[íi]odo\s+da\s+Exporta[çc][ãa]o/i.test(linha) ||
            /^Saldo\s+no\s+dia\s+da\s+exporta[çc][ãa]o/i.test(linha)
        );
    }

    function parseValorBr(valorTexto) {
        const negativo = valorTexto.trim().startsWith('-');
        const limpo = valorTexto.replace(/[^0-9,]/g, '').replace(',', '.');
        const num = parseFloat(limpo);
        if (isNaN(num)) return null;
        return { valor: Math.abs(num), negativo };
    }

    async function extrairLancamentosPdfC6(file, higienizarFn) {
        const pdfjsLib = await carregarPdfJs();
        const arrayBuffer = await file.arrayBuffer();
        const pdf = await abrirDocumentoPdf(pdfjsLib, arrayBuffer);

        const todasLinhas = [];
        for (let pageNum = 1; pageNum <= pdf.numPages; pageNum++) {
            const page = await pdf.getPage(pageNum);
            const textContent = await page.getTextContent();
            const linhasPagina = agruparItensPorLinha(textContent.items);
            todasLinhas.push(...linhasPagina);
        }

        let anoAtual = new Date().getFullYear();
        let mesContexto = null;
        let atingiuRodapeFinal = false;

        // Detecta ano inicial pelo cabeçalho "Período da Exportação: 24/09/2026 a 23/12/2026"
        for (const linha of todasLinhas.slice(0, 20)) {
            const mPeriodo = linha.match(/(\d{2})\/(\d{2})\/(\d{4})\s+a\s+(\d{2})\/(\d{2})\/(\d{4})/i);
            if (mPeriodo) {
                anoAtual = parseInt(mPeriodo[3], 10);
                break;
            }
        }

        const regexMesAno = /^(Janeiro|Fevereiro|Mar[çc]o|Abril|Maio|Junho|Julho|Agosto|Setembro|Outubro|Novembro|Dezembro)\s+(\d{4})\b/i;
        const regexInicioTransacao = /^(\d{2})\/(\d{2})\s+(\d{2})\/(\d{2})\s+(.*)$/;
        const regexValorFinal = /(-?\s*R\$\s*[\d\.]+,\d{2})\s*$/;

        const lancamentos = [];
        let ultimoLancamento = null;

        for (const linha of todasLinhas) {
            if (/^Atendimento\s+24\s+horas/i.test(linha)) {
                atingiuRodapeFinal = true;
                ultimoLancamento = null;
                continue;
            }
            if (atingiuRodapeFinal) continue;

            // Atualiza mês/ano do bloco (ex: "Novembro 2026 ( 01/11/2026 - 30/11/2026 )")
            const mMes = linha.match(regexMesAno);
            if (mMes) {
                mesContexto = MESES_PT[mMes[1].toLowerCase()] || null;
                anoAtual = parseInt(mMes[2], 10);
                ultimoLancamento = null;
                continue;
            }

            if (ehLinhaIgnorada(linha)) {
                ultimoLancamento = null;
                continue;
            }

            const mTrans = linha.match(regexInicioTransacao);
            if (mTrans) {
                const dia = mTrans[1];
                const mes = mTrans[2];
                let resto = mTrans[5].trim();

                let anoLanc = anoAtual;
                const mesNum = parseInt(mes, 10);
                if (mesContexto === 1 && mesNum === 12) {
                    anoLanc = anoAtual - 1;
                } else if (mesContexto === 12 && mesNum === 1) {
                    anoLanc = anoAtual + 1;
                }

                let valorInfo = null;
                const mValor = resto.match(regexValorFinal);
                if (mValor) {
                    valorInfo = parseValorBr(mValor[1]);
                    resto = resto.slice(0, mValor.index).trim();
                }

                const descricaoLimpa = removerPrefixoTipoC6(resto);
                const item = {
                    data: `${anoLanc}-${mes}-${dia}`,
                    descricao: descricaoLimpa,
                    valor: valorInfo ? valorInfo.valor : null,
                    tipo: valorInfo ? (valorInfo.negativo ? 2 : 1) : 2
                };

                lancamentos.push(item);
                ultimoLancamento = item;
            } else if (ultimoLancamento) {
                // Linha de continuação de descrição longa (ex.: "LTDA" na linha seguinte) ou valor deslocado
                let trecho = linha;
                const mValor = trecho.match(regexValorFinal);
                if (mValor && ultimoLancamento.valor === null) {
                    const valorInfo = parseValorBr(mValor[1]);
                    if (valorInfo) {
                        ultimoLancamento.valor = valorInfo.valor;
                        ultimoLancamento.tipo = valorInfo.negativo ? 2 : 1;
                    }
                    trecho = trecho.slice(0, mValor.index).trim();
                }

                if (trecho) {
                    ultimoLancamento.descricao = (ultimoLancamento.descricao + ' ' + trecho).replace(/\s{2,}/g, ' ').trim();
                }
            }
        }

        return lancamentos
            .filter(l => l.valor !== null && !isNaN(l.valor))
            .map(l => ({
                data: l.data,
                descricao: typeof higienizarFn === 'function' ? higienizarFn(l.descricao) : l.descricao,
                valor: l.valor,
                tipo: l.tipo
            }));
    }

    global.ExtratoPdfC6 = {
        extrairLancamentos: extrairLancamentosPdfC6
    };
})(window);
