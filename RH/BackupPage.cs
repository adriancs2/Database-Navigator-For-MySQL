using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class BackupPage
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
                Title = "Backup - Database Navigator for MySQL",
                BodyClass = "page-backup",
                ActiveNav = "backup",
                ShowSchemataPane = true,
                ExtraFooterText = StaticAsset.Script("/assets/js/backup-restore.js")
            };

            List<string> schemas = new List<string>();
            try { schemas = MySqlService.GetDatabases(active); } catch { }

            string dumpPath = MySqlCliService.FindBinary("mysqldump.exe", active.MySqlBinDirectory);

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append($@"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <button type='button' class='tab-btn active' data-tab='bk-tab-project'>Backup Project</button>
        <button type='button' class='tab-btn' data-tab='bk-tab-options'>Advanced Options</button>
    </div>
    <div class='tab-body'>
        <div class='section-header'>
            <div class='section-title'>Backup Project</div>
            <div class='section-subtitle'>Select a schema and tables to export to a .sql file</div>
        </div>");

            if (dumpPath == null)
            {
                sb.Append(@"
        <div id='bk-dump-missing' class='status-box status-error'>
            <strong>mysqldump.exe not found.</strong> Please set your MySQL Bin Directory in <a href='/connections'>Server Connections</a>, or choose the MySqlBackup.NET.RawBytes engine below.
        </div>");
            }

            sb.Append(@"
        <div id='bk-tab-project' class='tab-pane active'>
            <fieldset class='classic-fieldset'>
                <legend>General</legend>
                <div class='form-row'>
                    <label for='bk-engine'>Backup Engine:</label>
                    <select id='bk-engine'>
                        <option value='mysqldump' selected>mysqldump.exe (default)</option>
                        <option value='rawbytes'>MySqlBackup.NET.RawBytes</option>
                    </select>
                    <div id='bk-engine-hint' class='field-hint' hidden>Built in, no mysqldump.exe needed. Made for MySQL 8.0; other versions and MariaDB are untested.</div>
                </div>
                <div class='form-row form-row-2'>
                    <div>
                        <label for='bk-schema'>Schema to Backup:</label>
                        <select id='bk-schema'>
                            <option value=''>-- Select Schema --</option>");

            for (int i = 0; i < schemas.Count; i++)
            {
                string sEnc = WebApp.HtmlEncode(schemas[i]);
                sb.Append($@"
                            <option value='{WebApp.HtmlAttributeEncode(schemas[i])}'>{sEnc}</option>");
            }

            sb.Append(@"
                        </select>
                    </div>
                    <div>
                        <label for='bk-output'>Output SQL File:</label>
                        <div class='input-with-btn'>
                            <input type='text' id='bk-output' placeholder='Choose destination .sql file...' />
                            <button type='button' id='btn-bk-browse' class='btn-classic'><i class='fa-solid fa-folder-open' aria-hidden='true'></i>Browse...</button>
                        </div>
                    </div>
                </div>
            </fieldset>

            <fieldset class='classic-fieldset mt-12'>
                <legend>Backup Content (leave all checked for full schema dump)</legend>
                <div class='pane-toolbar'>
                    <button type='button' id='btn-bk-sel-all' class='btn-classic btn-xs'>Select All</button>
                    <button type='button' id='btn-bk-sel-none' class='btn-classic btn-xs'>Select None</button>
                    <span id='bk-table-count' class='hint-muted'>Select a schema to load tables.</span>
                </div>
                <div id='bk-tables-list' class='bk-tables-box'>
                    <div class='empty-hint'>No schema selected.</div>
                </div>
            </fieldset>
        </div>

        <div id='bk-tab-options' class='tab-pane'>
            <fieldset class='classic-fieldset'>
                <legend>Backup Options</legend>
                <div class='check-grid'>
                    <label class='check-label'><input type='checkbox' id='bk-single-tx' checked /> Single transaction (--single-transaction, recommended for InnoDB)</label>
                    <label class='check-label'><input type='checkbox' id='bk-drop' checked /> Add DROP TABLE IF EXISTS (--add-drop-table)</label>
                    <label class='check-label'><input type='checkbox' id='bk-routines' checked /> Include stored procedures &amp; functions (--routines)</label>
                    <label class='check-label'><input type='checkbox' id='bk-triggers' checked /> Include triggers (--triggers)</label>
                    <label class='check-label'><input type='checkbox' id='bk-nodata' /> Structure only (--no-data)</label>
                    <label class='check-label'><input type='checkbox' id='bk-nocreate' /> Data only (--no-create-info)</label>
                </div>
                <div id='bk-options-hint' class='field-hint' hidden>With MySqlBackup.NET.RawBytes: a single transaction requires every exported table to be InnoDB. Unchecked, tables are read without any lock, so stop writes to the schema first. Data only leaves out routines and triggers.</div>
            </fieldset>
        </div>

        <div id='bk-status' class='status-box mt-12' style='display:none;'></div>

        <div class='bottom-action-bar'>
            <button type='button' id='btn-bk-execute' class='btn-classic btn-primary'><i class='fa-solid fa-download' aria-hidden='true'></i>Execute Backup Now</button>
        </div>
    </div>
</div>");

            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }
    }
}
