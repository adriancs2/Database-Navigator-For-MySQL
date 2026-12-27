using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class BackupPageApi
    {
        public static void HandleRequest()
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.WriteError("No active MySQL connection.");
                return;
            }

            string action = ApiHelper.Param("action").Trim().ToLowerInvariant();
            try
            {
                switch (action)
                {
                    case "load-tables":
                        LoadTables(active);
                        break;

                    case "browse-output":
                        string schema = ApiHelper.Param("schema").Trim();
                        string defaultName = string.IsNullOrEmpty(schema)
                            ? $"backup_{DateTime.Now:yyyyMMdd_HHmm}.sql"
                            : $"{schema}_{DateTime.Now:yyyyMMdd_HHmm}.sql";
                        string path = NativeUi.SaveFile("Save MySQL Backup As", "SQL Files (*.sql)|*.sql|All Files (*.*)|*.*", defaultName);
                        ApiHelper.WriteSuccess("OK", new { path = path ?? "" });
                        break;

                    case "job-status":
                        JobTracker.WriteStatus();
                        break;

                    case "execute":
                        ExecuteBackup(active);
                        break;

                    default:
                        ApiHelper.WriteError("Unknown action: " + action, 400);
                        break;
                }
            }
            catch (Exception ex)
            {
                ApiHelper.WriteError(ex.Message, 500);
            }
        }

        private static void LoadTables(obConnectionProfile active)
        {
            string schema = ApiHelper.Param("schema").Trim();
            if (string.IsNullOrEmpty(schema))
            {
                ApiHelper.WriteHtml("<div class='empty-hint'>No schema selected.</div>");
                return;
            }

            var tables = MySqlService.GetTablesWithStats(active, schema);
            if (tables.Count == 0)
            {
                ApiHelper.WriteHtml("<div class='empty-hint'>No tables in this schema.</div>");
                return;
            }

            var sb = new StringBuilder();
            sb.Append("<table class='classic-grid'><thead><tr><th style='width:28px;'></th><th>Table</th><th class='num' style='width:80px;'>Rows</th><th style='width:100px;'>Data</th></tr></thead><tbody>");
            for (int i = 0; i < tables.Count; i++)
            {
                var t = tables[i];
                string tAttr = WebApp.HtmlAttributeEncode(t.TableName);
                sb.Append($@"
<tr>
    <td class='center'><input type='checkbox' class='bk-tbl-chk' value='{tAttr}' checked /></td>
    <td><i class='fa-solid fa-table ico-table' aria-hidden='true'></i>{WebApp.HtmlEncode(t.TableName)}</td>
    <td class='num'>{t.Rows:N0}</td>
    <td>{MySqlCliService.FormatBytes(t.DataLength)}</td>
</tr>");
            }
            sb.Append("</tbody></table>");
            ApiHelper.WriteHtml(sb.ToString());
        }

        private static void ExecuteBackup(obConnectionProfile active)
        {
            string schema = ApiHelper.Param("schema").Trim();
            string outputFile = ApiHelper.Param("output_file").Trim();
            string tablesCsv = ApiHelper.Param("tables").Trim();
            bool allTables = ApiHelper.ParamBool("all_tables", true);

            string engine = ApiHelper.Param("engine", "mysqldump").Trim().ToLowerInvariant();
            bool rawBytes = engine == "rawbytes";

            if (!rawBytes && engine != "mysqldump") { ApiHelper.WriteError("Unknown backup engine: " + engine); return; }
            if (string.IsNullOrEmpty(schema)) { ApiHelper.WriteError("Please select a schema."); return; }
            if (string.IsNullOrEmpty(outputFile)) { ApiHelper.WriteError("Please choose an output .sql file."); return; }

            var selectedTables = new List<string>();
            if (!allTables && !string.IsNullOrEmpty(tablesCsv))
            {
                string[] parts = tablesCsv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(parts[i]))
                        selectedTables.Add(parts[i].Trim());
                }
            }

            if (!allTables && selectedTables.Count == 0) { ApiHelper.WriteError("Please select at least one table."); return; }

            // Read the request now: the job outlives it.
            bool singleTx = ApiHelper.ParamBool("single_tx", true);
            bool addDrop = ApiHelper.ParamBool("add_drop", true);
            bool noData = ApiHelper.ParamBool("no_data", false);
            bool noCreate = ApiHelper.ParamBool("no_create", false);
            bool routines = ApiHelper.ParamBool("routines", true);
            bool triggers = ApiHelper.ParamBool("triggers", true);

            if (rawBytes && noData && noCreate) { ApiHelper.WriteError("Structure only and Data only cannot be combined."); return; }

            string jobId = JobTracker.Start(ct => rawBytes
                ? RawBytesBackupService.RunBackup(
                    active,
                    schema,
                    selectedTables,
                    outputFile,
                    singleTx, addDrop, noData, noCreate, routines, triggers, ct)
                : MySqlCliService.RunBackup(
                    active,
                    schema,
                    selectedTables,
                    outputFile,
                    singleTx, addDrop, noData, noCreate, routines, triggers, ct));

            ApiHelper.WriteSuccess("Backup started.", new { job_id = jobId });
        }
    }
}
