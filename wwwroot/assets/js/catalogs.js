document.addEventListener('DOMContentLoaded', function () {
    const schema = (typeof CURRENT_SCHEMA !== 'undefined') ? CURRENT_SCHEMA : '';

    const btnCreateSchema = document.getElementById('btn-create-schema');
    if (btnCreateSchema) {
        btnCreateSchema.addEventListener('click', async function () {
            const name = await showPrompt('Create Schema', 'Enter new schema (database) name:', 'Create');
            if (!name || !name.trim()) return;
            const fd = new FormData();
            fd.append('action', 'create-schema');
            fd.append('schema', name.trim());
            const data = await apiPost('/catalogsapi', fd);
            if (data.success) {
                window.location.href = '/catalogs?schema=' + encodeURIComponent(name.trim());
            } else {
                showToast(data.message, true);
            }
        });
    }

    const grid = document.getElementById('catalog-tables-grid');
    if (grid) {
        grid.addEventListener('click', async function (e) {
            const truncBtn = e.target.closest('.btn-tbl-truncate');
            if (truncBtn) {
                const tbl = truncBtn.getAttribute('data-table');
                if (!await showConfirm('Truncate Table', 'TRUNCATE TABLE `' + tbl + '`?\nAll rows will be deleted.', 'Truncate', true)) return;
                const fd = new FormData();
                fd.append('action', 'truncate-table');
                fd.append('schema', schema);
                fd.append('table', tbl);
                const data = await apiPost('/catalogsapi', fd);
                if (data.success) {
                    showToast(data.message, false);
                    setTimeout(function () { window.location.reload(); }, 400);
                } else {
                    showToast(data.message, true);
                }
                return;
            }

            const dropBtn = e.target.closest('.btn-tbl-drop');
            if (dropBtn) {
                const tbl = dropBtn.getAttribute('data-table');
                if (!await showConfirm('Drop Table', 'DROP TABLE `' + tbl + '`?\nThis cannot be undone.', 'Drop', true)) return;
                const fd = new FormData();
                fd.append('action', 'drop-table');
                fd.append('schema', schema);
                fd.append('table', tbl);
                const data = await apiPost('/catalogsapi', fd);
                if (data.success) {
                    showToast(data.message, false);
                    setTimeout(function () { window.location.reload(); }, 400);
                } else {
                    showToast(data.message, true);
                }
            }
        });
    }
});
