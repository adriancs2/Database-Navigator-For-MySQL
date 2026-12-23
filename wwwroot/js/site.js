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
    div.textContent = msg;
    container.appendChild(div);
    setTimeout(function () { div.remove(); }, 3500);
}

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
