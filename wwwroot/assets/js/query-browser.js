document.addEventListener('DOMContentLoaded', function () {
    const elSql = document.getElementById('qb-sql');
    const elSchema = document.getElementById('qb-schema');
    const elLimit = document.getElementById('qb-limit');
    const elResult = document.getElementById('qb-result-container');
    const elStatus = document.getElementById('qb-status-bar');
    const elHistory = document.getElementById('qb-history-list');

    const history = [];
    let activeEditCell = null;
    let activeEditOrigHtml = '';
    let ctxTargetCell = null;

    // Create classic Win32-style context menu for result cells
    const ctxMenu = document.createElement('div');
    ctxMenu.id = 'qb-context-menu';
    ctxMenu.className = 'qb-ctx-menu';
    ctxMenu.style.display = 'none';
    ctxMenu.innerHTML =
        "<button type='button' class='qb-ctx-item' data-act='copy-cell'><i class='fa-solid fa-copy' aria-hidden='true'></i>Copy Cell Value</button>" +
        "<button type='button' class='qb-ctx-item' data-act='copy-row-csv'><i class='fa-solid fa-file-csv' aria-hidden='true'></i>Copy Row as CSV</button>" +
        "<div class='qb-ctx-sep' data-edit-only='1'></div>" +
        "<button type='button' class='qb-ctx-item' data-act='edit-cell' data-edit-only='1'><i class='fa-solid fa-pen' aria-hidden='true'></i>Edit Cell (Double-click)</button>" +
        "<button type='button' class='qb-ctx-item' data-act='set-null' data-edit-only='1'><i class='fa-solid fa-ban' aria-hidden='true'></i>Set Cell to NULL</button>";
    document.body.appendChild(ctxMenu);

    function hideCtxMenu() {
        ctxMenu.style.display = 'none';
        ctxTargetCell = null;
    }

    function csvEscape(v) {
        const s = v == null ? '' : String(v);
        if (s.indexOf(',') >= 0 || s.indexOf('"') >= 0 || s.indexOf('\n') >= 0 || s.indexOf('\r') >= 0) {
            return '"' + s.replace(/"/g, '""') + '"';
        }
        return s;
    }

    async function copyText(text, label) {
        try {
            if (navigator.clipboard && navigator.clipboard.writeText) {
                await navigator.clipboard.writeText(text);
            } else {
                const ta = document.createElement('textarea');
                ta.value = text;
                ta.style.position = 'fixed';
                ta.style.left = '-9999px';
                document.body.appendChild(ta);
                ta.select();
                document.execCommand('copy');
                ta.remove();
            }
            showToast(label, false);
        } catch (err) {
            showToast('Copy failed: ' + err.message, true);
        }
    }

    function getTableMeta(cell) {
        const tbl = cell ? cell.closest('table.qb-result-grid') : null;
        if (!tbl) return null;
        const pkRaw = tbl.getAttribute('data-pk-cols') || '';
        return {
            tableEl: tbl,
            editable: tbl.getAttribute('data-editable') === '1',
            schema: tbl.getAttribute('data-schema') || '',
            table: tbl.getAttribute('data-table') || '',
            pkCols: pkRaw ? pkRaw.split(',') : []
        };
    }

    function getRowPkValues(tr, pkCols) {
        const map = {};
        const cells = tr.querySelectorAll('td.qb-cell');
        for (let i = 0; i < pkCols.length; i++) {
            const pkName = pkCols[i];
            for (let j = 0; j < cells.length; j++) {
                const col = cells[j].getAttribute('data-col') || '';
                if (col.toLowerCase() === pkName.toLowerCase()) {
                    map[pkName] = cells[j].getAttribute('data-val') || '';
                    break;
                }
            }
        }
        return map;
    }

    function renderCellDisplay(td, value, isNull) {
        td.classList.remove('qb-cell-editing');
        if (isNull) {
            td.setAttribute('data-null', '1');
            td.setAttribute('data-val', '');
            td.removeAttribute('title');
            td.innerHTML = "<span class='null-badge'>NULL</span>";
        } else {
            const s = value == null ? '' : String(value);
            td.setAttribute('data-null', '0');
            td.setAttribute('data-val', s);
            if (s.length > 240) {
                td.textContent = s.substring(0, 240) + '...';
                td.setAttribute('title', s.substring(0, 1000));
            } else {
                td.textContent = s;
                td.removeAttribute('title');
            }
        }
    }

    function cancelActiveEdit() {
        if (!activeEditCell) return;
        activeEditCell.classList.remove('qb-cell-editing');
        activeEditCell.innerHTML = activeEditOrigHtml;
        activeEditCell = null;
        activeEditOrigHtml = '';
    }

    async function commitCellUpdate(td, newValue, isNull) {
        const meta = getTableMeta(td);
        if (!meta || !meta.editable) {
            cancelActiveEdit();
            return;
        }
        const tr = td.closest('tr');
        const col = td.getAttribute('data-col') || '';
        const pkValues = getRowPkValues(tr, meta.pkCols);

        const fd = new FormData();
        fd.append('action', 'update-cell');
        fd.append('schema', meta.schema);
        fd.append('table', meta.table);
        fd.append('column', col);
        fd.append('value', isNull ? '' : newValue);
        fd.append('is_null', isNull ? '1' : '0');
        fd.append('pk_json', JSON.stringify(pkValues));

        try {
            const data = await apiPost('/queryapi', fd);
            if (data.success) {
                activeEditCell = null;
                activeEditOrigHtml = '';
                renderCellDisplay(td, newValue, isNull);
                td.classList.add('qb-cell-saved');
                setTimeout(function () { td.classList.remove('qb-cell-saved'); }, 900);
                showToast(data.message, false);
            } else {
                cancelActiveEdit();
                showToast(data.message, true);
            }
        } catch (err) {
            cancelActiveEdit();
            showToast(err.message, true);
        }
    }

    function beginInlineEdit(td) {
        if (!td || td.classList.contains('qb-cell-editing')) return;
        const meta = getTableMeta(td);
        if (!meta || !meta.editable) {
            showToast('Inline edit is available for single-table SELECT queries that include the Primary Key.', true);
            return;
        }
        if (td.getAttribute('data-blob') === '1') {
            showToast('Inline edit is not supported for BLOB columns.', true);
            return;
        }

        if (activeEditCell && activeEditCell !== td) {
            cancelActiveEdit();
        }

        activeEditCell = td;
        activeEditOrigHtml = td.innerHTML;
        const isNull = td.getAttribute('data-null') === '1';
        const origVal = isNull ? '' : (td.getAttribute('data-val') || '');

        td.classList.add('qb-cell-editing');
        td.innerHTML = '';

        const input = document.createElement('input');
        input.type = 'text';
        input.className = 'qb-inline-input';
        input.value = origVal;
        input.placeholder = 'Enter value (Esc to cancel)';
        td.appendChild(input);

        let finished = false;
        input.focus();
        input.select();

        input.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') {
                e.preventDefault();
                finished = true;
                cancelActiveEdit();
            } else if (e.key === 'Enter') {
                e.preventDefault();
                finished = true;
                if (!isNull && input.value === origVal) {
                    cancelActiveEdit();
                } else {
                    commitCellUpdate(td, input.value, false);
                }
            }
        });

        input.addEventListener('blur', function () {
            if (finished) return;
            finished = true;
            if (!isNull && input.value === origVal) {
                cancelActiveEdit();
            } else {
                commitCellUpdate(td, input.value, false);
            }
        });
    }

    // Right-click context menu on result cells
    elResult.addEventListener('contextmenu', function (e) {
        const td = e.target.closest('td.qb-cell');
        if (!td) return;
        e.preventDefault();

        ctxTargetCell = td;
        const meta = getTableMeta(td);
        const canEdit = !!(meta && meta.editable && td.getAttribute('data-blob') !== '1');

        ctxMenu.querySelectorAll('[data-edit-only="1"]').forEach(function (el) {
            el.style.display = canEdit ? '' : 'none';
        });

        ctxMenu.style.display = 'block';
        const menuW = ctxMenu.offsetWidth || 180;
        const menuH = ctxMenu.offsetHeight || 110;
        const x = Math.min(e.clientX, window.innerWidth - menuW - 8);
        const y = Math.min(e.clientY, window.innerHeight - menuH - 8);
        ctxMenu.style.left = Math.max(4, x) + 'px';
        ctxMenu.style.top = Math.max(4, y) + 'px';
    });

    // Context menu actions
    ctxMenu.addEventListener('click', function (e) {
        const btn = e.target.closest('.qb-ctx-item');
        if (!btn || !ctxTargetCell) return;
        const td = ctxTargetCell;
        const act = btn.getAttribute('data-act');
        hideCtxMenu();

        if (act === 'copy-cell') {
            const val = td.getAttribute('data-null') === '1' ? 'NULL' : (td.getAttribute('data-val') || '');
            copyText(val, 'Cell value copied to clipboard.');
        } else if (act === 'copy-row-csv') {
            const tr = td.closest('tr');
            if (!tr) return;
            const cells = tr.querySelectorAll('td.qb-cell');
            const vals = [];
            for (let i = 0; i < cells.length; i++) {
                const v = cells[i].getAttribute('data-null') === '1' ? 'NULL' : (cells[i].getAttribute('data-val') || '');
                vals.push(csvEscape(v));
            }
            copyText(vals.join(','), 'Row copied as CSV.');
        } else if (act === 'edit-cell') {
            beginInlineEdit(td);
        } else if (act === 'set-null') {
            activeEditCell = td;
            activeEditOrigHtml = td.innerHTML;
            commitCellUpdate(td, '', true);
        }
    });

    // Double-click cell for quick inline edit
    elResult.addEventListener('dblclick', function (e) {
        const td = e.target.closest('td.qb-cell');
        if (!td) return;
        hideCtxMenu();
        beginInlineEdit(td);
    });

    document.addEventListener('click', function (e) {
        if (!e.target.closest('#qb-context-menu')) {
            hideCtxMenu();
        }
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') {
            hideCtxMenu();
        }
    });

    function addHistory(sql) {
        const trimmed = sql.trim();
        if (!trimmed) return;
        history.unshift(trimmed);
        if (history.length > 30) history.pop();

        elHistory.innerHTML = '';
        history.forEach(function (q) {
            const div = document.createElement('div');
            div.className = 'qb-hist-item';
            div.textContent = q.replace(/\s+/g, ' ');
            div.title = q;
            div.addEventListener('click', function () { elSql.value = q; });
            elHistory.appendChild(div);
        });
    }

    async function runQuery(action) {
        const sql = elSql.value.trim();
        if (!sql) {
            showToast('Enter a SQL query first.', true);
            return;
        }

        cancelActiveEdit();
        hideCtxMenu();
        elStatus.textContent = 'Executing query...';
        const fd = new FormData();
        fd.append('action', action);
        fd.append('schema', elSchema.value.trim());
        fd.append('sql', sql);
        fd.append('limit', elLimit.value);

        try {
            const data = await apiPost('/queryapi', fd);
            elResult.innerHTML = data.html || '';
            elStatus.textContent = data.message || (data.success ? 'Done.' : 'Error.');
            if (data.success) addHistory(sql);
        } catch (e) {
            elResult.innerHTML = '<div class="status-box status-error"></div>';
            elResult.firstChild.textContent = e.message;
            elStatus.textContent = 'Request failed.';
        }
    }

    document.getElementById('btn-qb-exec').addEventListener('click', function () { runQuery('execute'); });
    document.getElementById('btn-qb-explain').addEventListener('click', function () { runQuery('explain'); });
    document.getElementById('btn-qb-clear').addEventListener('click', function () {
        elSql.value = '';
        elSql.focus();
    });

    elSql.addEventListener('keydown', function (e) {
        if ((e.ctrlKey && e.key === 'Enter') || e.key === 'F9') {
            e.preventDefault();
            runQuery('execute');
        }
    });

    document.querySelectorAll('.qb-snippet').forEach(function (btn) {
        btn.addEventListener('click', function () {
            const snip = btn.getAttribute('data-sql') || '';
            const pos = elSql.selectionStart || elSql.value.length;
            elSql.value = elSql.value.slice(0, pos) + snip + elSql.value.slice(pos);
            elSql.focus();
        });
    });

    document.querySelectorAll('.qb-tbl-item').forEach(function (item) {
        item.addEventListener('dblclick', function () {
            const tbl = item.getAttribute('data-table');
            const schema = elSchema.value.trim();
            elSql.value = schema
                ? 'SELECT * FROM `' + schema + '`.`' + tbl + '` LIMIT ' + elLimit.value
                : 'SELECT * FROM `' + tbl + '` LIMIT ' + elLimit.value;
            runQuery('execute');
        });
    });

    if (typeof QB_AUTO_RUN !== 'undefined' && QB_AUTO_RUN) {
        runQuery('execute');
    }
});
