document.addEventListener('DOMContentLoaded', function () {
    // BACKUP PAGE
    const bkSchema = document.getElementById('bk-schema');
    const bkOutput = document.getElementById('bk-output');
    const bkTables = document.getElementById('bk-tables-list');
    const bkCount = document.getElementById('bk-table-count');
    const bkStatus = document.getElementById('bk-status');

    if (bkSchema) {
        const bkEngine = document.getElementById('bk-engine');

        function applyEngine() {
            const raw = bkEngine.value === 'rawbytes';
            document.getElementById('bk-engine-hint').hidden = !raw;
            document.getElementById('bk-options-hint').hidden = !raw;
            const missing = document.getElementById('bk-dump-missing');
            if (missing) missing.hidden = raw;
        }
        bkEngine.addEventListener('change', applyEngine);
        applyEngine();

        bkSchema.addEventListener('change', async function () {
            const s = bkSchema.value;
            if (!s) {
                bkTables.innerHTML = "<div class='empty-hint'>No schema selected.</div>";
                bkCount.textContent = 'Select a schema to load tables.';
                return;
            }
            bkCount.textContent = 'Loading tables...';
            const fd = new FormData();
            fd.append('action', 'load-tables');
            fd.append('schema', s);
            const html = await apiPostText('/backupapi', fd);
            bkTables.innerHTML = html;
            const total = bkTables.querySelectorAll('.bk-tbl-chk').length;
            bkCount.textContent = total + ' table(s) loaded.';
        });

        document.getElementById('btn-bk-sel-all').addEventListener('click', function () {
            bkTables.querySelectorAll('.bk-tbl-chk').forEach(function (c) { c.checked = true; });
        });
        document.getElementById('btn-bk-sel-none').addEventListener('click', function () {
            bkTables.querySelectorAll('.bk-tbl-chk').forEach(function (c) { c.checked = false; });
        });

        document.getElementById('btn-bk-browse').addEventListener('click', async function () {
            const fd = new FormData();
            fd.append('action', 'browse-output');
            fd.append('schema', bkSchema.value);
            const data = await apiPost('/backupapi', fd);
            if (data.success && data.data && data.data.path) {
                bkOutput.value = data.data.path;
            }
        });

        document.getElementById('btn-bk-execute').addEventListener('click', async function () {
            const allChks = Array.from(bkTables.querySelectorAll('.bk-tbl-chk'));
            const checked = allChks.filter(function (c) { return c.checked; }).map(function (c) { return c.value; });
            const allSelected = (allChks.length === 0 || checked.length === allChks.length);

            const btn = this;
            btn.disabled = true;
            bkStatus.style.display = 'block';
            bkStatus.className = 'status-box';
            bkStatus.textContent = 'Running ' + bkEngine.options[bkEngine.selectedIndex].text + '... please wait.';

            const fd = new FormData();
            fd.append('action', 'execute');
            fd.append('engine', bkEngine.value);
            fd.append('schema', bkSchema.value);
            fd.append('output_file', bkOutput.value);
            fd.append('all_tables', allSelected ? '1' : '0');
            fd.append('tables', checked.join(','));
            fd.append('single_tx', document.getElementById('bk-single-tx').checked ? '1' : '0');
            fd.append('add_drop', document.getElementById('bk-drop').checked ? '1' : '0');
            fd.append('routines', document.getElementById('bk-routines').checked ? '1' : '0');
            fd.append('triggers', document.getElementById('bk-triggers').checked ? '1' : '0');
            fd.append('no_data', document.getElementById('bk-nodata').checked ? '1' : '0');
            fd.append('no_create', document.getElementById('bk-nocreate').checked ? '1' : '0');

            try {
                const data = await runJob('/backupapi', fd);
                bkStatus.className = data.success ? 'status-box status-ok' : 'status-box status-error';
                bkStatus.textContent = data.message;
            } catch (e) {
                bkStatus.className = 'status-box status-error';
                bkStatus.textContent = e.message;
            }
            btn.disabled = false;
        });
    }

    // RESTORE PAGE
    const rsFile = document.getElementById('rs-file');
    const rsStatus = document.getElementById('rs-status');
    if (rsFile) {
        async function browseRestoreFile() {
            const fd = new FormData();
            fd.append('action', 'browse-file');
            const data = await apiPost('/restoreapi', fd);
            if (data.success && data.data && data.data.path) {
                rsFile.value = data.data.path;
            }
        }

        document.getElementById('btn-rs-browse').addEventListener('click', browseRestoreFile);
        document.getElementById('btn-rs-browse-bottom').addEventListener('click', browseRestoreFile);

        document.getElementById('btn-rs-start').addEventListener('click', async function () {
            const btn = this;
            const modeEl = document.querySelector('input[name="rs-target-mode"]:checked');
            const mode = modeEl ? modeEl.value : 'another';
            const customSchema = document.getElementById('rs-schema-custom').value.trim();
            const selSchema = document.getElementById('rs-schema-select').value.trim();
            const targetSchema = customSchema || selSchema;

            if (!await showConfirm('Start Restore', 'Restore "' + rsFile.value + '"?\nExisting tables in the target schema may be overwritten.', 'Restore', true)) return;

            btn.disabled = true;
            rsStatus.style.display = 'block';
            rsStatus.className = 'status-box';
            rsStatus.textContent = 'Restoring SQL file via mysql.exe... please wait.';

            const fd = new FormData();
            fd.append('action', 'start');
            fd.append('input_file', rsFile.value);
            fd.append('target_mode', mode);
            fd.append('target_schema', targetSchema);
            fd.append('ignore_errors', document.getElementById('rs-ignore-errors').checked ? '1' : '0');
            fd.append('create_db', document.getElementById('rs-create-db').checked ? '1' : '0');
            fd.append('charset', document.getElementById('rs-charset').value);

            try {
                const data = await runJob('/restoreapi', fd);
                rsStatus.className = data.success ? 'status-box status-ok' : 'status-box status-error';
                rsStatus.textContent = data.message;
            } catch (e) {
                rsStatus.className = 'status-box status-error';
                rsStatus.textContent = e.message;
            }
            btn.disabled = false;
        });
    }
});
