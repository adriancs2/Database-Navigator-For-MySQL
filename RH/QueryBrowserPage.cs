using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    /// <summary>
    /// Classic MySQL Query Browser view:
    /// Toolbar (Execute, Explain, Clear, Row Limit), SQL Query Area, Result Grid,
    /// and right-hand Schemata / Tables browser.
    /// </summary>
    public static class QueryBrowserPage
    {
        public static void HandleRequest()
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.Redirect("/connections");
                return;
            }

            string schema = ApiHelper.Param("schema").Trim();
            string table = ApiHelper.Param("table").Trim();

            if (string.IsNullOrEmpty(schema))
                schema = active.DefaultDatabase ?? "";

            string initialSql = "";
            if (!string.IsNullOrEmpty(schema) && !string.IsNullOrEmpty(table))
            {
                initialSql = $"SELECT * FROM `{MySqlService.EscapeIdentifier(schema)}`.`{MySqlService.EscapeIdentifier(table)}` LIMIT 500";
            }

            var pt = new PageTemplate
            {
                Title = "Query Browser - Database Navigator for MySQL",
                BodyClass = "page-query",
                ActiveNav = "query",
                SelectedSchema = schema,
                ShowSchemataPane = true,
                ExtraFooterText = StaticAsset.Script("/assets/js/query-browser.js")
            };

            List<obTableStat> tables = new List<obTableStat>();
            if (!string.IsNullOrEmpty(schema))
            {
                try { tables = MySqlService.GetTablesWithStats(active, schema); } catch { }
            }

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append($@"
<div class='qb-toolbar'>
    <button type='button' id='btn-qb-exec' class='btn-classic btn-primary' title='Execute Query (Ctrl+Enter)'><i class='fa-solid fa-play' aria-hidden='true'></i>Execute</button>
    <button type='button' id='btn-qb-explain' class='btn-classic' title='EXPLAIN current query'><i class='fa-solid fa-diagram-project' aria-hidden='true'></i>Explain</button>
    <button type='button' id='btn-qb-clear' class='btn-classic'><i class='fa-solid fa-eraser' aria-hidden='true'></i>Clear</button>
    <span class='toolbar-sep'></span>
    <label class='toolbar-label'>Schema:
        <input type='text' id='qb-schema' value='{WebApp.HtmlAttributeEncode(schema)}' style='width:140px;' placeholder='(default)' />
    </label>
    <label class='toolbar-label'>Max Rows:
        <select id='qb-limit'>
            <option value='200'>200</option>
            <option value='500' selected>500</option>
            <option value='1000'>1,000</option>
            <option value='5000'>5,000</option>
        </select>
    </label>
    <span class='toolbar-sep'></span>
    <button type='button' class='btn-classic btn-xs qb-snippet' data-sql='SELECT * FROM '>SELECT</button>
    <button type='button' class='btn-classic btn-xs qb-snippet' data-sql=' WHERE '>WHERE</button>
    <button type='button' class='btn-classic btn-xs qb-snippet' data-sql=' ORDER BY '>ORDER BY</button>
    <button type='button' class='btn-classic btn-xs qb-snippet' data-sql=' GROUP BY '>GROUP BY</button>
</div>

<div class='qb-layout'>
    <div class='qb-main'>
        <div class='qb-editor-box'>
            <div class='qb-box-caption'>SQL Query Area <span class='hint-muted'>(Ctrl+Enter to execute)</span></div>
            <textarea id='qb-sql' class='sql-textarea qb-sql-area' spellcheck='false' placeholder='SELECT * FROM ...'>{WebApp.HtmlEncode(initialSql)}</textarea>
        </div>
        <div class='qb-result-box'>
            <div id='qb-result-container' class='qb-result-scroll'>
                <div class='empty-box'>Run a SQL query to see results here.</div>
            </div>
            <div id='qb-status-bar' class='qb-status-bar'>Ready.</div>
        </div>
    </div>

    <div class='qb-right-pane'>
        <div class='panel-caption'>Tables in {WebApp.HtmlEncode(string.IsNullOrEmpty(schema) ? "(none)" : schema)}</div>
        <div class='qb-table-list'>");

            for (int i = 0; i < tables.Count; i++)
            {
                string tEnc = WebApp.HtmlEncode(tables[i].TableName);
                string tAttr = WebApp.HtmlAttributeEncode(tables[i].TableName);
                sb.Append($@"
            <div class='qb-tbl-item' data-table='{tAttr}' title='Double-click to SELECT * FROM {tAttr}'>
                <i class='fa-solid fa-table ico-table' aria-hidden='true'></i><span>{tEnc}</span>
            </div>");
            }
            if (tables.Count == 0)
                sb.Append("<div class='empty-hint'>Select a schema on the left to list its tables.</div>");

            sb.Append($@"
        </div>
        <div class='panel-caption mt-8'>Query History</div>
        <div id='qb-history-list' class='qb-history-list'>
            <div class='empty-hint'>No queries run yet.</div>
        </div>
    </div>
</div>
<script>
const QB_AUTO_RUN = {(!string.IsNullOrEmpty(initialSql) ? "true" : "false")};
</script>");

            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }
    }
}
