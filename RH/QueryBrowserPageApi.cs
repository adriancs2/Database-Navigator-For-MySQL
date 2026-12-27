using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;
using Newtonsoft.Json;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class QueryBrowserPageApi
    {
        public static void HandleRequest()
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.WriteError("No active MySQL connection.", 400);
                return;
            }

            string action = ApiHelper.Param("action").Trim().ToLowerInvariant();
            string schema = ApiHelper.Param("schema").Trim();
            string sql = ApiHelper.Param("sql").Trim();
            int maxRows = Math.Max(1, Math.Min(10000, ApiHelper.ParamInt("limit", 500)));

            try
            {
                switch (action)
                {
                    case "execute":
                    case "explain":
                        if (string.IsNullOrWhiteSpace(sql))
                        {
                            ApiHelper.WriteError("SQL query is empty.");
                            return;
                        }
                        string finalSql = action == "explain" ? "EXPLAIN " + sql : sql;
                        var res = MySqlService.ExecuteQuery(active, schema, finalSql, maxRows);
                        if (!res.Success)
                        {
                            ApiHelper.WriteJson(new
                            {
                                success = false,
                                message = res.ErrorMessage,
                                elapsed_ms = Math.Round(res.ElapsedMs, 1),
                                html = $"<div class='status-box status-error'>{WebApp.HtmlEncode(res.ErrorMessage)}</div>"
                            });
                            return;
                        }

                        string html = RenderResultHtml(res);
                        string editHint = res.IsEditable ? " | Double-click cell to edit, right-click for copy options" : " | Right-click cell for copy options";
                        string statusMsg = res.HasResultSet
                            ? $"{res.Rows.Count:N0} row(s) fetched in {res.ElapsedMs / 1000.0:0.0000}s" + (res.Truncated ? $" (truncated at {maxRows:N0})" : "") + editHint
                            : $"Query OK, {res.AffectedRows:N0} row(s) affected ({res.ElapsedMs / 1000.0:0.0000}s)";

                        ApiHelper.WriteJson(new
                        {
                            success = true,
                            message = statusMsg,
                            elapsed_ms = Math.Round(res.ElapsedMs, 1),
                            html
                        });
                        break;

                    case "update-cell":
                        HandleUpdateCell(active);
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

        private static void HandleUpdateCell(obConnectionProfile active)
        {
            string schema = ApiHelper.Param("schema").Trim();
            string table = ApiHelper.Param("table").Trim();
            string column = ApiHelper.Param("column").Trim();
            string value = ApiHelper.Param("value");
            bool isNull = ApiHelper.ParamBool("is_null", false);
            string pkJson = ApiHelper.Param("pk_json").Trim();

            Dictionary<string, string> pkValues = null;
            if (!string.IsNullOrEmpty(pkJson))
            {
                pkValues = JsonConvert.DeserializeObject<Dictionary<string, string>>(pkJson);
            }

            string err = MySqlService.UpdateSingleCell(active, schema, table, column, value, isNull, pkValues, out int affected);
            if (err != null)
            {
                ApiHelper.WriteError(err);
                return;
            }

            ApiHelper.WriteSuccess($"Updated `{column}` ({affected} row affected).");
        }

        private static string RenderResultHtml(obQueryResult res)
        {
            if (!res.HasResultSet)
            {
                return $"<div class='status-box status-ok'>Query executed successfully. Affected rows: <strong>{res.AffectedRows:N0}</strong> ({res.ElapsedMs:F1} ms)</div>";
            }

            string editableAttr = res.IsEditable ? "1" : "0";
            string schemaAttr = WebApp.HtmlAttributeEncode(res.EditSchema);
            string tableAttr = WebApp.HtmlAttributeEncode(res.EditTable);
            string pkColsAttr = WebApp.HtmlAttributeEncode(string.Join(",", res.PrimaryKeyColumns));

            var sb = new StringBuilder();
            sb.Append($@"<table class='classic-grid qb-result-grid' data-editable='{editableAttr}' data-schema='{schemaAttr}' data-table='{tableAttr}' data-pk-cols='{pkColsAttr}'><thead><tr><th class='row-num-col'>#</th>");
            for (int c = 0; c < res.Columns.Count; c++)
                sb.Append($"<th data-col='{WebApp.HtmlAttributeEncode(res.Columns[c])}'>{WebApp.HtmlEncode(res.Columns[c])}</th>");
            sb.Append("</tr></thead><tbody>");

            for (int r = 0; r < res.Rows.Count; r++)
            {
                sb.Append($"<tr><td class='row-num-col'>{r + 1}</td>");
                var row = res.Rows[r];
                var nulls = res.NullFlags[r];
                var blobs = res.BlobFlags[r];

                for (int c = 0; c < row.Count; c++)
                {
                    string colAttr = WebApp.HtmlAttributeEncode(res.Columns[c]);
                    if (nulls[c])
                    {
                        sb.Append($"<td class='qb-cell' data-col='{colAttr}' data-val='' data-null='1' data-blob='0'><span class='null-badge'>NULL</span></td>");
                    }
                    else if (blobs[c])
                    {
                        string valAttr = WebApp.HtmlAttributeEncode(row[c] ?? "");
                        sb.Append($"<td class='qb-cell' data-col='{colAttr}' data-val='{valAttr}' data-null='0' data-blob='1'><span class='blob-badge'>{WebApp.HtmlEncode(row[c])}</span></td>");
                    }
                    else
                    {
                        string val = row[c] ?? "";
                        string valAttr = WebApp.HtmlAttributeEncode(val);
                        string display = val.Length > 240 ? val.Substring(0, 240) + "..." : val;
                        string titleAttr = val.Length > 240 ? $" title='{WebApp.HtmlAttributeEncode(val.Substring(0, Math.Min(val.Length, 1000)))}'" : "";
                        sb.Append($"<td class='qb-cell' data-col='{colAttr}' data-val='{valAttr}' data-null='0' data-blob='0'{titleAttr}>{WebApp.HtmlEncode(display)}</td>");
                    }
                }
                sb.Append("</tr>");
            }

            if (res.Rows.Count == 0)
                sb.Append($"<tr><td colspan='{res.Columns.Count + 1}' class='empty-row'>(0 rows returned)</td></tr>");

            sb.Append("</tbody></table>");
            return sb.ToString();
        }
    }
}
