document.addEventListener('DOMContentLoaded', function () {
    const profiles = (typeof CONN_PROFILES !== 'undefined') ? CONN_PROFILES : [];

    const elId = document.getElementById('conn-id');
    const elName = document.getElementById('conn-name');
    const elHost = document.getElementById('conn-host');
    const elPort = document.getElementById('conn-port');
    const elUser = document.getElementById('conn-user');
    const elPass = document.getElementById('conn-pass');
    const elPassHint = document.getElementById('pass-hint');
    const elDb = document.getElementById('conn-db');
    const elSsl = document.getElementById('conn-ssl');
    const elBinDir = document.getElementById('conn-bindir');
    const elTimeout = document.getElementById('conn-timeout');
    const elDefault = document.getElementById('conn-default');
    const elLegend = document.getElementById('form-legend');
    const elTestBox = document.getElementById('conn-test-result');
    const btnDelete = document.getElementById('btn-delete-conn');

    function resetForm() {
        elId.value = '';
        elName.value = '';
        elHost.value = 'localhost';
        elPort.value = '3306';
        elUser.value = 'root';
        elPass.value = '';
        elPassHint.style.display = 'none';
        elDb.value = '';
        elSsl.value = 'Preferred';
        elBinDir.value = '';
        elTimeout.value = '60';
        elDefault.checked = false;
        elLegend.textContent = 'New Connection Settings';
        btnDelete.style.display = 'none';
        elTestBox.style.display = 'none';
    }

    function loadProfileIntoForm(id) {
        const p = profiles.find(function (x) { return x.Id === id; });
        if (!p) return;
        elId.value = p.Id;
        elName.value = p.Name || '';
        elHost.value = p.Host || 'localhost';
        elPort.value = p.Port || 3306;
        elUser.value = p.Username || 'root';
        elPass.value = '';
        elPassHint.style.display = p.HasPassword ? 'block' : 'none';
        elDb.value = p.DefaultDatabase || '';
        elSsl.value = p.SslMode || 'Preferred';
        elBinDir.value = p.MySqlBinDirectory || '';
        elTimeout.value = p.CommandTimeoutSeconds || 60;
        elDefault.checked = !!p.IsDefault;
        elLegend.textContent = 'Edit Connection: ' + p.Name;
        btnDelete.style.display = 'inline-flex';
        elTestBox.style.display = 'none';
    }

    function buildFormData(action) {
        const fd = new FormData();
        fd.append('action', action);
        fd.append('id', elId.value);
        fd.append('name', elName.value);
        fd.append('host', elHost.value);
        fd.append('port', elPort.value);
        fd.append('username', elUser.value);
        fd.append('password', elPass.value);
        fd.append('default_db', elDb.value);
        fd.append('ssl_mode', elSsl.value);
        fd.append('bin_dir', elBinDir.value);
        fd.append('timeout', elTimeout.value);
        fd.append('is_default', elDefault.checked ? '1' : '0');
        return fd;
    }

    function showTestStatus(ok, msg) {
        elTestBox.style.display = 'block';
        elTestBox.className = ok ? 'status-box status-ok' : 'status-box status-error';
        elTestBox.textContent = msg;
    }

    document.getElementById('btn-new-conn').addEventListener('click', resetForm);

    document.getElementById('conn-list-container').addEventListener('click', async function (e) {
        const useBtn = e.target.closest('.btn-conn-use');
        if (useBtn) {
            const id = useBtn.getAttribute('data-id');
            const fd = new FormData();
            fd.append('action', 'connect');
            fd.append('id', id);
            const data = await apiPost('/connectionsapi', fd);
            if (data.success) {
                window.location.href = '/catalogs';
            } else {
                showToast(data.message, true);
            }
            return;
        }

        const editBtn = e.target.closest('.btn-conn-edit');
        const card = e.target.closest('.conn-card');
        if (editBtn) {
            loadProfileIntoForm(editBtn.getAttribute('data-id'));
        } else if (card) {
            loadProfileIntoForm(card.getAttribute('data-id'));
        }
    });

    document.getElementById('btn-test-conn').addEventListener('click', async function () {
        showTestStatus(true, 'Testing connection...');
        try {
            const data = await apiPost('/connectionsapi', buildFormData('test'));
            showTestStatus(data.success, data.message);
        } catch (e) {
            showTestStatus(false, e.message);
        }
    });

    document.getElementById('btn-save-conn').addEventListener('click', async function () {
        try {
            const data = await apiPost('/connectionsapi', buildFormData('save'));
            if (data.success) {
                showToast(data.message, false);
                setTimeout(function () { window.location.reload(); }, 400);
            } else {
                showTestStatus(false, data.message);
            }
        } catch (e) {
            showTestStatus(false, e.message);
        }
    });

    document.getElementById('btn-save-connect').addEventListener('click', async function () {
        try {
            const data = await apiPost('/connectionsapi', buildFormData('save-connect'));
            if (data.success) {
                window.location.href = '/catalogs';
            } else {
                showTestStatus(false, data.message);
            }
        } catch (e) {
            showTestStatus(false, e.message);
        }
    });

    btnDelete.addEventListener('click', async function () {
        if (!elId.value) return;
        if (!await showConfirm('Delete Connection', 'Delete this saved connection?', 'Delete', true)) return;
        const fd = new FormData();
        fd.append('action', 'delete');
        fd.append('id', elId.value);
        const data = await apiPost('/connectionsapi', fd);
        if (data.success) {
            window.location.reload();
        } else {
            showToast(data.message, true);
        }
    });

    document.getElementById('btn-browse-bindir').addEventListener('click', async function () {
        const fd = new FormData();
        fd.append('action', 'browse-bindir');
        fd.append('initial', elBinDir.value);
        try {
            const data = await apiPost('/connectionsapi', fd);
            if (data.success && data.data && data.data.path) {
                elBinDir.value = data.data.path;
            }
        } catch (e) {
            showToast(e.message, true);
        }
    });

    // Auto-select active profile into form if one exists
    const active = profiles.find(function (p) { return p.IsActive; }) || profiles[0];
    if (active) {
        loadProfileIntoForm(active.Id);
    }
});
