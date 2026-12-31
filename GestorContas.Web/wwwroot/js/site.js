function abrirModal(url, titulo, tamanho = '') {
    $('#mainModalLabel').text(titulo);
    $('#mainModalBody').html('<div class="text-center"><div class="spinner-border text-primary" role="status"><span class="visually-hidden">Loading...</span></div></div>');
    
    // Reset e aplica tamanho
    $('#mainModal .modal-dialog').removeClass('modal-sm modal-lg modal-xl modal-fullscreen-custom').addClass(tamanho);
    
    $('#mainModal').modal('show');

        $.get(url, function (data) {
            $('#mainModalBody').html(data);
            bindFormEvents();
            initAutocomplete('[name="Descricao"]', '/Lancamentos/GetDescricoes');
            initMasks();
            
            // Foca na descrição após carregar o modal
            setTimeout(function() {
                $('#mainModalBody').find('[name="Descricao"]').focus();
            }, 100);
        });
}

function bindFormEvents() {
    $('#mainModalBody form').on('submit', function (e) {
        e.preventDefault();
        var form = $(this);
        var url = form.attr('action');
        var formData = new FormData(this);

        $.ajax({
            url: url,
            type: 'POST',
            data: formData,
            processData: false,
            contentType: false,
            success: function (response) {
                // Se a resposta for um objeto JSON com sucesso
                if (response.success) {
                    $('#mainModal').modal('hide');
                    if (typeof Filtrar === 'function') {
                        Filtrar();
                    } else {
                        location.reload();
                    }
                } else {
                    // Se falhar (validação), o controller deve retornar o PartialView com os erros
                    $('#mainModalBody').html(response);
                    bindFormEvents();
                    initAutocomplete('[name="Descricao"]', '/Lancamentos/GetDescricoes');
                    initMasks();
                    
                    setTimeout(function() {
                        $('#mainModalBody').find('.input-validation-error').first().focus();
                    }, 100);
                }
            },
            error: function (xhr) {
                // Se o retorno for HTML (erro de validação), substitui o conteúdo
                if (xhr.status === 400 || xhr.status === 200) {
                    $('#mainModalBody').html(xhr.responseText);
                    bindFormEvents();
                    initAutocomplete('[name="Descricao"]', '/Lancamentos/GetDescricoes');
                    initMasks();
                    
                    setTimeout(function() {
                        $('#mainModalBody').find('[name="Descricao"]').focus();
                    }, 100);
                } else {
                    showToast('Ocorreu um erro ao salvar os dados.', 'Erro', 'danger');
                }
            }
        });
    });
}

function initAutocomplete(selector, url) {
    const $elem = $(selector);
    if ($elem.length === 0) return;

    $elem.autocomplete({
        source: function (request, response) {
            $.getJSON(url, { term: request.term }, response);
        },
        minLength: 2,
        select: function (event, ui) {
            $(this).val(ui.item.value);
            return false;
        }
    });

    const instance = $elem.autocomplete("instance");
    if (instance) {
        instance._renderItem = function (ul, item) {
            return $("<li>")
                .append("<div class='d-flex align-items-center py-1'><i class='bi bi-clock-history me-2 text-muted'></i>" + item.value + "</div>")
                .appendTo(ul);
        };
    }
}

function showToast(message, title = 'Notificação', type = 'info') {
    const toastElement = document.getElementById('liveToast');
    const toastBody = document.getElementById('toastMessage');
    const toastTitle = document.getElementById('toastTitle');
    const toastIcon = document.getElementById('toastIcon');

    toastBody.innerText = message;
    toastTitle.innerText = title;

    // Configura ícone e cor baseado no tipo
    toastIcon.className = 'bi me-2';
    toastElement.className = 'toast';

    if (type === 'success') {
        toastIcon.classList.add('bi-check-circle-fill', 'text-success');
        toastElement.classList.add('border-success');
    } else if (type === 'danger') {
        toastIcon.classList.add('bi-exclamation-triangle-fill', 'text-danger');
        toastElement.classList.add('border-danger');
    } else {
        toastIcon.classList.add('bi-info-circle-fill', 'text-primary');
        toastElement.classList.add('border-primary');
    }

    const toast = new bootstrap.Toast(toastElement);
    toast.show();
}

$(document).ready(function () {
    // Intercepta cliques em botões/links que devem abrir em modal
    $(document).on('click', '.btn-modal', function (e) {
        e.preventDefault();
        var url = $(this).attr('href') || $(this).data('url');
        
        // Passa os filtros atuais para o modal, caso existam (útil para Lançamentos)
        const form = $('#formCadastro');
        if (form.length > 0 && !url.includes('?')) {
            url += '?' + form.serialize();
        } else if (form.length > 0) {
            url += '&' + form.serialize();
        }
        
        var titulo = $(this).attr('title') || $(this).data('titulo') || 'Cadastro';
        var tamanho = $(this).data('tamanho') || '';
        abrirModal(url, titulo, tamanho);
    });

    // Delegar eventos de replicação para qualquer tela (caso necessário no futuro)
    $(document).on('click', '.btn-visualizar-nf', function (e) {
        e.preventDefault();
        const btn = $(this);
        const url = btn.data('url');
        const downloadUrl = btn.data('download-url');
        const titulo = btn.data('titulo') || 'Nota Fiscal Emitida';

        $('#modalVisualizarNfTitulo').text(titulo);
        $('#iframeVisualizarNf').attr('src', url);
        $('#btnBaixarNfModal').attr('href', downloadUrl);
        $('#btnAbrirNovaAbaNfModal').attr('href', url);

        const modalEl = document.getElementById('modalVisualizarNotaFiscal');
        if (modalEl) {
            bootstrap.Modal.getOrCreateInstance(modalEl).show();
        }
    });

    $(document).on('hidden.bs.modal', '#modalVisualizarNotaFiscal', function () {
        $('#iframeVisualizarNf').attr('src', 'about:blank');
    });

    // Impressão direta de relatórios (Anexo X) via iframe oculto, sem abrir nova aba/janela
    window.imprimirRelatorioDireto = function (url) {
        if (!url) return;
        const iframeId = 'iframeImpressaoDiretaMei';
        const antigo = document.getElementById(iframeId);
        if (antigo) antigo.remove();

        const iframe = document.createElement('iframe');
        iframe.id = iframeId;
        iframe.style.position = 'fixed';
        iframe.style.right = '0';
        iframe.style.bottom = '0';
        iframe.style.width = '0';
        iframe.style.height = '0';
        iframe.style.border = '0';
        iframe.style.visibility = 'hidden';

        iframe.onload = function () {
            try {
                const win = iframe.contentWindow;
                if (win) {
                    win.focus();
                    win.print();
                }
            } catch (err) {
                console.error('Erro na impressão direta:', err);
                showToast('Não foi possível iniciar a impressão direta.', 'Erro', 'danger');
            }
        };

        iframe.src = url;
        document.body.appendChild(iframe);
    };

    $(document).on('submit', '.form-ajax-replicate', function (e) {
        e.preventDefault();
        const form = $(this);
        const confirmMsg = form.data('confirm');

        Swal.fire({
            title: 'Confirmar Replicação',
            text: confirmMsg,
            icon: 'question',
            showCancelButton: true,
            confirmButtonColor: '#198754',
            cancelButtonColor: '#6c757d',
            confirmButtonText: 'Sim, replicar!',
            cancelButtonText: 'Cancelar'
        }).then((result) => {
            if (result.isConfirmed) {
                $.post(form.attr('action'), form.serialize(), function (response) {
                    if (response.success) {
                        if (typeof Filtrar === 'function') Filtrar();
                        else location.reload();
                        showToast('Registro replicado com sucesso!', 'Sucesso', 'success');
                    }
                }).fail(function () {
                    showToast('Erro ao replicar registro.', 'Erro', 'danger');
                });
            }
        });
    });

    initAutocomplete('[name="Descricao"]', '/Lancamentos/GetDescricoes');
    initMasks();

    $('.js-btn-backup-db, #btnBackupDb').on('click', async function () {
        const $btn = $(this);
        const originalHtml = $btn.html();

        $btn.prop('disabled', true)
            .html('<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>Gerando...');

        try {
            const response = await fetch('/Home/BaixarBackup', { method: 'GET' });
            if (!response.ok) {
                throw new Error(`Erro HTTP ${response.status}`);
            }

            const blob = await response.blob();
            const suggestedName = response.headers.get('X-Backup-FileName') || 'GestorContas_copia.db';

            if (window.showSaveFilePicker) {
                try {
                    const handle = await window.showSaveFilePicker({
                        suggestedName: suggestedName,
                        types: [{
                            description: 'Arquivo de Cópia de Segurança (.db)',
                            accept: { 'application/octet-stream': ['.db'] }
                        }]
                    });
                    const writable = await handle.createWritable();
                    await writable.write(blob);
                    await writable.close();
                    showToast(`Cópia de segurança salva: ${handle.name}`, 'Cópia Concluída', 'success');
                } catch (pickerErr) {
                    if (pickerErr && pickerErr.name === 'AbortError') {
                        return; // Usuário cancelou a janela de salvar
                    }
                    throw pickerErr;
                }
            } else {
                const url = URL.createObjectURL(blob);
                const a = document.createElement('a');
                a.href = url;
                a.download = suggestedName;
                document.body.appendChild(a);
                a.click();
                a.remove();
                URL.revokeObjectURL(url);
                showToast(`Download iniciado: ${suggestedName}`, 'Cópia Concluída', 'success');
            }
        } catch (err) {
            console.error('Erro na cópia de segurança:', err);
            showToast('Não foi possível gerar a cópia de segurança dos seus dados.', 'Erro', 'danger');
        } finally {
            $btn.prop('disabled', false).html(originalHtml);
        }
    });
});

function initMasks() {
    $('.money-mask').each(function () {
        const $el = $(this);
        const raw = ($el.val() || '').toString().trim();
        if (raw !== '') {
            // Normaliza valores vindos do servidor sem 2 casas decimais (ex.: "97,4" ou "51" -> "97,40" / "51,00")
            let normalized = raw;
            if (normalized.includes(',') && normalized.includes('.')) {
                normalized = normalized.replace(/\./g, '').replace(',', '.');
            } else if (normalized.includes(',')) {
                normalized = normalized.replace(',', '.');
            }
            const num = parseFloat(normalized);
            if (!isNaN(num)) {
                $el.val(num.toFixed(2).replace('.', ','));
            }
        }
    });
    $('.money-mask').mask('#.##0,00', { reverse: true });
}
