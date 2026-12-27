// Shared Pageless frontend helpers
async function apiPost(url, formData) {
    const res = await fetch(url, { method: 'POST', body: formData });
    if (!res.ok && res.status !== 400) {
        throw new Error('Server error ' + res.status);
    }
    return await res.json();
}

async function apiPostText(url, formData) {
    const res = await fetch(url, { method: 'POST', body: formData });
    if (!res.ok && res.status !== 400) {
        throw new Error('Server error ' + res.status);
    }
    return await res.text();
}

function showToast(msg, isError) {
    const container = document.getElementById('toast-container');
    if (!container) return;
    const div = document.createElement('div');
    div.className = isError ? 'toast toast-err' : 'toast';
    div.setAttribute('role', 'status');
    const icon = document.createElement('i');
    icon.className = isError ? 'fa-solid fa-circle-exclamation' : 'fa-solid fa-circle-check';
    const text = document.createElement('span');
    text.textContent = msg;
    div.appendChild(icon);
    div.appendChild(text);
    container.appendChild(div);
    setTimeout(function () { div.remove(); }, 3500);
}

// HTML replacements for confirm() / prompt(), which would show "127.0.0.1:port says".
function openAppDialog(options) {
    return new Promise(function (resolve) {
        const dlg = document.getElementById('app-dialog');
        const input = document.getElementById('app-dialog-input');
        const ok = document.getElementById('app-dialog-ok');
        document.getElementById('app-dialog-title').textContent = options.title;
        document.getElementById('app-dialog-body').textContent = options.body;
        ok.textContent = options.okLabel || 'OK';
        ok.classList.toggle('btn-danger-solid', !!options.danger);
        input.hidden = !options.prompt;
        input.value = '';
        dlg.returnValue = 'cancel';   // Esc closes without setting it
        dlg.addEventListener('close', function () {
            const accepted = dlg.returnValue === 'ok';
            resolve(options.prompt ? (accepted ? input.value.trim() : '') : accepted);
        }, { once: true });
        dlg.showModal();
        (options.prompt ? input : ok).focus();
    });
}

function showConfirm(title, body, okLabel, danger) {
    return openAppDialog({ title: title, body: body, okLabel: okLabel, danger: danger });
}

function showPrompt(title, body, okLabel) {
    return openAppDialog({ title: title, body: body, okLabel: okLabel, prompt: true });
}

// Starts a background job (backup / restore), then polls until it finishes.
async function runJob(url, formData) {
    const started = await apiPost(url, formData);
    if (!started.success) return started;
    while (true) {
        await new Promise(function (r) { setTimeout(r, 600); });
        const fd = new FormData();
        fd.append('action', 'job-status');
        fd.append('job_id', started.data.job_id);
        const status = await apiPost(url, fd);
        if (!status.success) return status;
        if (status.data.Done) return { success: status.data.Success, message: status.data.Message };
    }
}

// DevTools is off in Release builds, so unexpected failures must be visible.
window.addEventListener('unhandledrejection', function (e) {
    showToast(e.reason && e.reason.message ? e.reason.message : 'Unexpected error.', true);
});

document.addEventListener('DOMContentLoaded', function () {
    // Global connection switcher
    const connSelect = document.getElementById('global-conn-select');
    if (connSelect) {
        connSelect.addEventListener('change', async function () {
            const id = connSelect.value;
            if (!id) return;
            const fd = new FormData();
            fd.append('action', 'connect');
            fd.append('id', id);
            try {
                const data = await apiPost('/connectionsapi', fd);
                if (data.success) {
                    window.location.reload();
                } else {
                    showToast(data.message, true);
                }
            } catch (e) {
                showToast(e.message, true);
            }
        });
    }

    // Sidebar schemata live filter & scroll position persistence
    const filterInput = document.getElementById('sidebar-schema-filter');
    const schemaList = document.getElementById('sidebar-schemata-list');
    if (schemaList) {
        const SCROLL_KEY = 'dbnav_schemata_scroll';
        const savedScroll = sessionStorage.getItem(SCROLL_KEY);
        if (savedScroll !== null) {
            const pos = parseInt(savedScroll, 10);
            if (!isNaN(pos)) {
                schemaList.scrollTop = pos;
            }
        } else {
            const activeItem = schemaList.querySelector('.schema-item.active');
            if (activeItem && activeItem.scrollIntoView) {
                activeItem.scrollIntoView({ block: 'nearest' });
            }
        }

        schemaList.addEventListener('scroll', function () {
            sessionStorage.setItem(SCROLL_KEY, String(schemaList.scrollTop));
        });

        schemaList.addEventListener('click', function (e) {
            if (e.target.closest('.schema-item')) {
                sessionStorage.setItem(SCROLL_KEY, String(schemaList.scrollTop));
            }
        });
    }

    if (filterInput && schemaList) {
        filterInput.addEventListener('input', function () {
            const q = filterInput.value.trim().toLowerCase();
            const items = schemaList.querySelectorAll('.schema-item');
            for (let i = 0; i < items.length; i++) {
                const name = items[i].getAttribute('data-schema') || '';
                items[i].style.display = (!q || name.indexOf(q) >= 0) ? '' : 'none';
            }
        });
    }

    // Client-side tab switching (for tabs using data-tab / data-subtab)
    document.addEventListener('click', function (e) {
        const tabBtn = e.target.closest('button[data-tab]');
        if (tabBtn) {
            const targetId = tabBtn.getAttribute('data-tab');
            const strip = tabBtn.parentElement;
            strip.querySelectorAll('button[data-tab]').forEach(function (b) { b.classList.remove('active'); });
            tabBtn.classList.add('active');
            const body = strip.nextElementSibling;
            if (body) {
                body.querySelectorAll(':scope > .tab-pane').forEach(function (p) {
                    p.classList.toggle('active', p.id === targetId);
                });
            }
            return;
        }

        const subBtn = e.target.closest('button[data-subtab]');
        if (subBtn) {
            const targetId = subBtn.getAttribute('data-subtab');
            const strip = subBtn.parentElement;
            strip.querySelectorAll('button[data-subtab]').forEach(function (b) { b.classList.remove('active'); });
            subBtn.classList.add('active');
            const body = strip.nextElementSibling;
            if (body) {
                body.querySelectorAll('.sub-pane').forEach(function (p) {
                    p.classList.toggle('active', p.id === targetId);
                });
            }
        }
    });
});
