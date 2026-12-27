using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    /// <summary>
    /// Classic MySQL Administrator Restore screen:
    /// File to restore, Target Schema (Original vs Another schema), Options, Charset, Open & Start Restore.
    /// </summary>
    public static class RestorePage
    {
        public static void HandleRequest()
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.Redirect("/connections");
                return;
            }

            var pt = new PageTemplate
            {
                Title = "Restore - Database Navigator for MySQL",
                BodyClass = "page-restore",
                ActiveNav = "restore",
                ShowSchemataPane = true,
                ExtraFooterText = StaticAsset.Script("/assets/js/backup-restore.js")
            };

            List<string> schemas = new List<string>();
            try { schemas = MySqlService.GetDatabases(active); } catch { }

            string mysqlPath = MySqlCliService.FindBinary("mysql.exe", active.MySqlBinDirectory);

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append(@"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <span class='tab-btn active'>General</span>
    </div>
    <div class='tab-body'>
        <div class='section-header'>
            <div class='section-title'>Restore Options</div>
            <div class='section-subtitle'>Please select how the backup should be restored.</div>
        </div>");

            if (mysqlPath == null)
            {
                sb.Append(@"
        <div class='status-box status-error'>
            <strong>mysql.exe not found.</strong> Please set your MySQL Bin Directory in <a href='/connections'>Server Connections</a>.
        </div>");
            }

            sb.Append(@"
        <fieldset class='classic-fieldset'>
            <legend>General</legend>
            <div class='form-row'>
                <label for='rs-file'>File to restore:</label>
                <div class='input-with-btn'>
                    <input type='text' id='rs-file' placeholder='Select a .sql backup file...' />
                    <button type='button' id='btn-rs-browse' class='btn-classic'><i class='fa-solid fa-folder-open' aria-hidden='true'></i>Open Backup File</button>
                </div>
            </div>

            <div class='form-row'>
                <label>Target Schema:</label>
                <div class='radio-stack'>
                    <label class='check-label'>
                        <input type='radio' name='rs-target-mode' value='original' />
                        Original schema (uses CREATE DATABASE / USE statements inside the SQL file)
                    </label>
                    <label class='check-label'>
                        <input type='radio' name='rs-target-mode' value='another' checked />
                        Another schema:
                        <select id='rs-schema-select' style='width:240px; margin-left:8px;'>
                            <option value=''>-- Select Schema --</option>");

            for (int i = 0; i < schemas.Count; i++)
            {
                string sEnc = WebApp.HtmlEncode(schemas[i]);
                sb.Append($@"
                            <option value='{WebApp.HtmlAttributeEncode(schemas[i])}'>{sEnc}</option>");
            }

            sb.Append(@"
                        </select>
                        <input type='text' id='rs-schema-custom' placeholder='or type new schema name' style='width:180px; margin-left:6px;' />
                    </label>
                </div>
            </div>
        </fieldset>

        <fieldset class='classic-fieldset mt-12'>
            <legend>Options</legend>
            <div class='check-grid'>
                <label class='check-label'><input type='checkbox' id='rs-ignore-errors' /> Ignore Errors (--force)</label>
                <label class='check-label'><input type='checkbox' id='rs-create-db' checked /> Create database(s) if they don't exist</label>
            </div>
        </fieldset>

        <fieldset class='classic-fieldset mt-12'>
            <legend>Character Set</legend>
            <div class='form-row form-row-2'>
                <div>
                    <label for='rs-charset'>File Charset:</label>
                    <select id='rs-charset'>
                        <option value='utf8mb4' selected>utf8mb4</option>
                        <option value='utf8'>utf8</option>
                        <option value='latin1'>latin1</option>
                    </select>
                </div>
                <div class='field-hint' style='align-self:center;'>
                    UTF-8 BOM, UTF-16, and UTF-32 SQL files are automatically detected and streamed as clean UTF-8 to mysql.exe.
                </div>
            </div>
        </fieldset>

        <div id='rs-status' class='status-box mt-12' style='display:none;'></div>

        <div class='bottom-action-bar'>
            <button type='button' id='btn-rs-browse-bottom' class='btn-classic'><i class='fa-solid fa-folder-open' aria-hidden='true'></i>Open Backup File</button>
            <button type='button' id='btn-rs-start' class='btn-classic btn-primary'><i class='fa-solid fa-upload' aria-hidden='true'></i>Start Restore</button>
        </div>
    </div>
</div>");

            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }
    }
}
