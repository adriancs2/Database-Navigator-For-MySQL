document.addEventListener('DOMContentLoaded', function () {
    const schema = (typeof CURRENT_SCHEMA !== 'undefined') ? CURRENT_SCHEMA : '';

    const btnCreateSchema = document.getElementById('btn-create-schema');
    if (btnCreateSchema) {
        btnCreateSchema.addEventListener('click', async function () {
            const name = prompt('Enter new schema (database) name:');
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
                if (!confirm('TRUNCATE TABLE `' + tbl + '`? All rows will be deleted.')) return;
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
                if (!confirm('DROP TABLE `' + tbl + '`? This cannot be undone.')) return;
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
