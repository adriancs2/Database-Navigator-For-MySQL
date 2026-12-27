document.addEventListener('DOMContentLoaded', function () {
    const tbody = document.getElementById('te-cols-body');
    const elTable = document.getElementById('te-table-name');
    const elSchema = document.getElementById('te-schema');
    const elComment = document.getElementById('te-comment');
    const elEngine = document.getElementById('te-engine');
    const elCollation = document.getElementById('te-collation');
    const elDdl = document.getElementById('te-ddl-text');
    const elStatus = document.getElementById('te-ddl-status');

    function escId(s) {
        return '`' + String(s || '').replace(/`/g, '``') + '`';
    }
    function escStr(s) {
        return "'" + String(s || '').replace(/\\/g, '\\\\').replace(/'/g, "\\'") + "'";
    }

    function readRows() {
        const rows = [];
        tbody.querySelectorAll('tr').forEach(function (tr) {
            const name = tr.querySelector('.col-name').value.trim();
            const type = tr.querySelector('.col-type').value.trim();
            if (!name || !type) return;
            rows.push({
                origName: tr.getAttribute('data-orig-name') || '',
                pk: tr.querySelector('.col-pk').checked,
                name: name,
                type: type,
                nn: tr.querySelector('.col-nn').checked,
                ai: tr.querySelector('.col-ai').checked,
                un: tr.querySelector('.col-un').checked,
                zf: tr.querySelector('.col-zf').checked,
                bin: tr.querySelector('.col-bin').checked,
                def: tr.querySelector('.col-def').value,
                cmt: tr.querySelector('.col-cmt').value.trim()
            });
        });
        return rows;
    }

    function buildColDef(r) {
        let s = escId(r.name) + ' ' + r.type;
        if (r.un) s += ' UNSIGNED';
        if (r.zf) s += ' ZEROFILL';
        if (r.nn) s += ' NOT NULL';
        else s += ' NULL';
        if (r.ai) s += ' AUTO_INCREMENT';
        else if (r.def !== '') {
            const upper = r.def.trim().toUpperCase();
            if (upper === 'NULL' || upper === 'CURRENT_TIMESTAMP' || upper === 'CURRENT_TIMESTAMP()')
                s += ' DEFAULT ' + upper;
            else if (/^-?\d+(\.\d+)?$/.test(r.def.trim()))
                s += ' DEFAULT ' + r.def.trim();
            else
                s += ' DEFAULT ' + escStr(r.def);
        }
        if (r.cmt) s += ' COMMENT ' + escStr(r.cmt);
        return s;
    }

    function generateSql() {
        const schema = elSchema.value.trim();
        const tbl = elTable.value.trim();
        const rows = readRows();

        if (TE_IS_NEW) {
            const lines = rows.map(function (r) { return '  ' + buildColDef(r); });
            const pks = rows.filter(function (r) { return r.pk; }).map(function (r) { return escId(r.name); });
            if (pks.length > 0) lines.push('  PRIMARY KEY (' + pks.join(', ') + ')');
            let sql = 'CREATE TABLE ' + escId(schema) + '.' + escId(tbl) + ' (\n' + lines.join(',\n') + '\n)';
            sql += ' ENGINE=' + elEngine.value;
            if (elCollation.value.trim()) sql += ' COLLATE=' + elCollation.value.trim();
            if (elComment.value.trim()) sql += ' COMMENT=' + escStr(elComment.value.trim());
            return sql + ';';
        } else {
            const clauses = [];
            const currentOrigs = new Set();
            rows.forEach(function (r) {
                if (r.origName) {
                    currentOrigs.add(r.origName);
                    if (r.origName !== r.name) {
                        clauses.push('CHANGE COLUMN ' + escId(r.origName) + ' ' + buildColDef(r));
                    } else {
                        clauses.push('MODIFY COLUMN ' + buildColDef(r));
                    }
                } else {
                    clauses.push('ADD COLUMN ' + buildColDef(r));
                }
            });
            if (typeof TE_ORIG_COLS !== 'undefined') {
                TE_ORIG_COLS.forEach(function (oc) {
                    if (!currentOrigs.has(oc.Name)) {
                        clauses.push('DROP COLUMN ' + escId(oc.Name));
                    }
                });
            }
            if (elComment.value.trim()) clauses.push('COMMENT=' + escStr(elComment.value.trim()));
            return 'ALTER TABLE ' + escId(schema) + '.' + escId(TE_ORIG_TABLE) + '\n  ' + clauses.join(',\n  ') + ';';
        }
    }

    document.getElementById('btn-add-col').addEventListener('click', function () {
        const tr = document.createElement('tr');
        tr.setAttribute('data-orig-name', '');
        tr.innerHTML =
            "<td class='center'><input type='checkbox' class='col-pk' /></td>" +
            "<td><input type='text' class='cell-input col-name' placeholder='column_name' /></td>" +
            "<td><input type='text' class='cell-input col-type' value='VARCHAR(100)' /></td>" +
            "<td class='center'><input type='checkbox' class='col-nn' /></td>" +
            "<td class='center'><input type='checkbox' class='col-ai' /></td>" +
            "<td class='flags-cell'><label><input type='checkbox' class='col-un' /> UN</label><label><input type='checkbox' class='col-zf' /> ZF</label><label><input type='checkbox' class='col-bin' /> BIN</label></td>" +
            "<td><input type='text' class='cell-input col-def' placeholder='NULL' /></td>" +
            "<td><input type='text' class='cell-input col-cmt' /></td>" +
            "<td class='center'><button type='button' class='btn-classic btn-xs btn-danger btn-del-col' title='Remove column' aria-label='Remove column'><i class='fa-solid fa-xmark' aria-hidden='true'></i></button></td>";
        tbody.appendChild(tr);
        tr.querySelector('.col-name').focus();
    });

    tbody.addEventListener('click', function (e) {
        const del = e.target.closest('.btn-del-col');
        if (del) {
            del.closest('tr').remove();
        }
    });

    document.getElementById('btn-preview-ddl').addEventListener('click', function () {
        elDdl.value = generateSql();
        const ddlTab = document.querySelector('button[data-tab="te-tab-ddl"]');
        if (ddlTab) ddlTab.click();
    });

    async function runDdl(sql) {
        elStatus.style.display = 'block';
        elStatus.className = 'status-box';
        elStatus.textContent = 'Executing DDL...';

        const fd = new FormData();
        fd.append('action', 'exec-ddl');
        fd.append('schema', elSchema.value.trim());
        fd.append('sql', sql);

        try {
            const data = await apiPost('/table-editorapi', fd);
            if (data.success) {
                elStatus.className = 'status-box status-ok';
                elStatus.textContent = data.message;
                showToast(data.message, false);
                setTimeout(function () {
                    window.location.href = '/table-editor?schema=' + encodeURIComponent(elSchema.value.trim()) + '&table=' + encodeURIComponent(elTable.value.trim());
                }, 500);
            } else {
                elStatus.className = 'status-box status-error';
                elStatus.textContent = data.message;
                showToast(data.message, true);
            }
        } catch (e) {
            elStatus.className = 'status-box status-error';
            elStatus.textContent = e.message;
        }
    }

    document.getElementById('btn-apply-table').addEventListener('click', async function () {
        const sql = generateSql();
        elDdl.value = sql;
        const ddlTab = document.querySelector('button[data-tab="te-tab-ddl"]');
        if (ddlTab) ddlTab.click();
        if (await showConfirm('Execute this SQL?', sql, 'Execute')) {
            runDdl(sql);
        }
    });

    document.getElementById('btn-exec-ddl').addEventListener('click', function () {
        runDdl(elDdl.value);
    });
});
