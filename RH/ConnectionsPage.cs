using System;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    /// <summary>
    /// Server Connection Config page. All profiles are encrypted on disk using
    /// Windows DPAPI (DataProtectionScope.CurrentUser), bound to this machine and Windows account.
    /// </summary>
    public static class ConnectionsPage
    {
        public static void HandleRequest()
        {
            var pt = new PageTemplate
            {
                Title = "Server Connections - Database Navigator for MySQL",
                BodyClass = "page-connections",
                ActiveNav = "connections",
                ShowSchemataPane = true,
                ExtraFooterText = StaticAsset.Script("/assets/js/connections.js")
            };

            var profiles = ConnectionConfigStore.GetAll();
            var active = ConnectionConfigStore.GetActive();
            string detectedMysql = MySqlCliService.FindBinary("mysql.exe", active?.MySqlBinDirectory) ?? "(not auto-detected)";
            string detectedDump = MySqlCliService.FindBinary("mysqldump.exe", active?.MySqlBinDirectory) ?? "(not auto-detected)";

            string accountEnc = WebApp.HtmlEncode(ConnectionConfigStore.CurrentWindowsAccount);
            string machineEnc = WebApp.HtmlEncode(ConnectionConfigStore.CurrentMachineName);
            string storePathEnc = WebApp.HtmlEncode(ConnectionConfigStore.StorageFilePath);
            string mysqlPathEnc = WebApp.HtmlEncode(detectedMysql);
            string dumpPathEnc = WebApp.HtmlEncode(detectedDump);

            // Emit sanitized profiles (never expose raw password text to DOM)
            var clientList = new System.Collections.Generic.List<object>(profiles.Count);
            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                clientList.Add(new
                {
                    p.Id,
                    p.Name,
                    p.Host,
                    p.Port,
                    p.Username,
                    HasPassword = !string.IsNullOrEmpty(p.Password),
                    p.DefaultDatabase,
                    p.SslMode,
                    p.MySqlBinDirectory,
                    p.CommandTimeoutSeconds,
                    p.IsDefault,
                    IsActive = active != null && string.Equals(active.Id, p.Id, StringComparison.OrdinalIgnoreCase)
                });
            }

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append($@"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <span class='tab-btn active'>Stored Connections</span>
    </div>
    <div class='tab-body'>
        <div class='section-header'>
            <div class='section-title'>Server Connection Configuration</div>
            <div class='section-subtitle'>Manage MySQL server profiles. Credentials are encrypted with your Windows User Profile key (DPAPI).</div>
        </div>

        <div class='dpapi-banner'>
            <div class='dpapi-title'><i class='fa-solid fa-shield-halved' aria-hidden='true'></i>Windows User Profile Encryption (DPAPI - CurrentUser)</div>
            <div class='dpapi-meta'>
                <span><strong>Account:</strong> {accountEnc}</span>
                <span><strong>Machine:</strong> {machineEnc}</span>
                <span><strong>Encrypted Store:</strong> <code>{storePathEnc}</code></span>
            </div>
            <div class='dpapi-note'>This file can only be decrypted on this machine while signed into this Windows user account.</div>
        </div>

        <div class='conn-grid'>
            <div class='conn-list-pane'>
                <div class='pane-toolbar'>
                    <span class='pane-title'>Saved Connections ({profiles.Count})</span>
                    <button type='button' id='btn-new-conn' class='btn-classic'><i class='fa-solid fa-plus' aria-hidden='true'></i>New Connection</button>
                </div>
                <div id='conn-list-container' class='conn-list'>
                    {ConnectionsPageApi.RenderConnectionListHtml(profiles, active?.Id)}
                </div>
            </div>

            <div class='conn-form-pane'>
                <fieldset class='classic-fieldset'>
                    <legend id='form-legend'>Connection Settings</legend>
                    <input type='hidden' id='conn-id' value='' />

                    <div class='form-row'>
                        <label for='conn-name'>Connection Name:</label>
                        <input type='text' id='conn-name' placeholder='e.g. Local MySQL 8' />
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-host'>Server Host:</label>
                            <input type='text' id='conn-host' value='localhost' placeholder='localhost or IP' />
                        </div>
                        <div>
                            <label for='conn-port'>Port:</label>
                            <input type='number' id='conn-port' value='3306' min='1' max='65535' />
                        </div>
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-user'>Username:</label>
                            <input type='text' id='conn-user' value='root' />
                        </div>
                        <div>
                            <label for='conn-pass'>Password:</label>
                            <input type='password' id='conn-pass' placeholder='Enter password' autocomplete='off' />
                            <div id='pass-hint' class='field-hint' style='display:none;'>Leave blank to keep the currently encrypted password.</div>
                        </div>
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-db'>Default Schema (Optional):</label>
                            <input type='text' id='conn-db' placeholder='e.g. adriancs' />
                        </div>
                        <div>
                            <label for='conn-ssl'>SSL Mode:</label>
                            <select id='conn-ssl'>
                                <option value='Preferred'>Preferred</option>
                                <option value='None'>None</option>
                                <option value='Required'>Required</option>
                                <option value='VerifyCA'>VerifyCA</option>
                                <option value='VerifyFull'>VerifyFull</option>
                            </select>
                        </div>
                    </div>
                    <div class='form-row'>
                        <label for='conn-bindir'>MySQL Bin Directory (for Backup/Restore):</label>
                        <div class='input-with-btn'>
                            <input type='text' id='conn-bindir' placeholder='Optional: auto-detected from PATH and standard install folders' />
                            <button type='button' id='btn-browse-bindir' class='btn-classic'><i class='fa-solid fa-folder-open' aria-hidden='true'></i>Browse...</button>
                        </div>
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-timeout'>Command Timeout (sec):</label>
                            <input type='number' id='conn-timeout' value='60' min='5' max='3600' />
                        </div>
                        <div class='checkbox-wrap'>
                            <label class='check-label'>
                                <input type='checkbox' id='conn-default' />
                                Set as default connection on startup
                            </label>
                        </div>
                    </div>

                    <div id='conn-test-result' class='status-box' style='display:none;'></div>

                    <div class='form-actions'>
                        <button type='button' id='btn-test-conn' class='btn-classic'><i class='fa-solid fa-plug' aria-hidden='true'></i>Test Connection</button>
                        <button type='button' id='btn-save-conn' class='btn-classic btn-primary'><i class='fa-solid fa-lock' aria-hidden='true'></i>Save Encrypted</button>
                        <button type='button' id='btn-save-connect' class='btn-classic'><i class='fa-solid fa-link' aria-hidden='true'></i>Save &amp; Connect</button>
                        <button type='button' id='btn-delete-conn' class='btn-classic btn-danger' style='display:none;'><i class='fa-solid fa-trash' aria-hidden='true'></i>Delete</button>
                    </div>
                </fieldset>

                <fieldset class='classic-fieldset mt-12'>
                    <legend>Detected MySQL CLI Tools</legend>
                    <div class='kv-line'><span>mysql.exe:</span> <code>{mysqlPathEnc}</code></div>
                    <div class='kv-line'><span>mysqldump.exe:</span> <code>{dumpPathEnc}</code></div>
                </fieldset>
            </div>
        </div>
    </div>
</div>
<script>
const CONN_PROFILES = {ApiHelper.ToJs(clientList)};
</script>");

            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }
    }
}
