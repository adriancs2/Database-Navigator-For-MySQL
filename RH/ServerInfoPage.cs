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
    /// Handles Server Information, Startup Variables, User Administration,
    /// Active Threads (Processlist), and Health/Status views.
    /// </summary>
    public static class ServerInfoPage
    {
        public static void HandleRequest(string section)
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.Redirect("/connections");
                return;
            }

            var pt = new PageTemplate
            {
                Title = "Server Administration - Database Navigator for MySQL",
                BodyClass = "page-server-info",
                ActiveNav = section,
                ShowSchemataPane = true
            };

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append("<div class='workspace-tabs'><div class='tab-strip'>");
            sb.Append($"<a href='/server-info' class='tab-btn {(section == "server-info" ? "active" : "")}'>Server Information</a>");
            sb.Append($"<a href='/variables' class='tab-btn {(section == "variables" ? "active" : "")}'>Startup Variables</a>");
            sb.Append($"<a href='/users' class='tab-btn {(section == "users" ? "active" : "")}'>User Administration</a>");
            sb.Append($"<a href='/processlist' class='tab-btn {(section == "processlist" ? "active" : "")}'>Active Threads</a>");
            sb.Append($"<a href='/health' class='tab-btn {(section == "health" ? "active" : "")}'>Health &amp; Status</a>");
            sb.Append("</div><div class='tab-body'>");

            try
            {
                switch (section)
                {
                    case "variables":
                        RenderKeyValueTable(sb, "MySQL Server Variables", MySqlService.GetKeyValueShow(active, "SHOW GLOBAL VARIABLES"), ApiHelper.Param("q"));
                        break;
                    case "health":
                        RenderKeyValueTable(sb, "MySQL Global Status", MySqlService.GetKeyValueShow(active, "SHOW GLOBAL STATUS"), ApiHelper.Param("q"));
                        break;
                    case "processlist":
                        RenderQueryTable(sb, "Active Server Connections (SHOW FULL PROCESSLIST)", MySqlService.ExecuteQuery(active, null, "SHOW FULL PROCESSLIST", 500));
                        break;
                    case "users":
                        RenderQueryTable(sb, "MySQL User Accounts", MySqlService.ExecuteQuery(active, null, "SELECT User, Host, plugin, account_locked, password_expired FROM mysql.user ORDER BY User, Host", 500));
                        break;
                    default:
                        RenderServerSummary(sb, active);
                        break;
                }
            }
            catch (Exception ex)
            {
                sb.Append($"<div class='status-box status-error'>{WebApp.HtmlEncode(ex.Message)}</div>");
            }

            sb.Append("</div></div>");
            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }

        private static void RenderServerSummary(StringBuilder sb, obConnectionProfile active)
        {
            var vars = MySqlService.GetKeyValueShow(active, "SHOW GLOBAL VARIABLES");
            var status = MySqlService.GetKeyValueShow(active, "SHOW GLOBAL STATUS");

            string Get(SortedDictionary<string, string> d, string k) => d.TryGetValue(k, out string v) ? WebApp.HtmlEncode(v) : "-";

            sb.Append($@"
<div class='section-header'>
    <div class='section-title'>Server Information</div>
    <div class='section-subtitle'>Connected to {WebApp.HtmlEncode(active.DisplayAddress)}</div>
</div>
<div class='info-cards'>
    <fieldset class='classic-fieldset'>
        <legend>Server Details</legend>
        <div class='kv-line'><span>Version:</span> <strong>{Get(vars, "version")}</strong></div>
        <div class='kv-line'><span>Version Comment:</span> <strong>{Get(vars, "version_comment")}</strong></div>
        <div class='kv-line'><span>Compile OS / Arch:</span> <strong>{Get(vars, "version_compile_os")} ({Get(vars, "version_compile_machine")})</strong></div>
        <div class='kv-line'><span>Hostname:</span> <strong>{Get(vars, "hostname")}</strong></div>
        <div class='kv-line'><span>Port:</span> <strong>{Get(vars, "port")}</strong></div>
        <div class='kv-line'><span>Data Directory:</span> <code>{Get(vars, "datadir")}</code></div>
        <div class='kv-line'><span>Default Charset:</span> <strong>{Get(vars, "character_set_server")}</strong></div>
    </fieldset>
    <fieldset class='classic-fieldset'>
        <legend>Runtime Status</legend>
        <div class='kv-line'><span>Uptime (seconds):</span> <strong>{Get(status, "Uptime")}</strong></div>
        <div class='kv-line'><span>Threads Connected:</span> <strong>{Get(status, "Threads_connected")}</strong></div>
        <div class='kv-line'><span>Threads Running:</span> <strong>{Get(status, "Threads_running")}</strong></div>
        <div class='kv-line'><span>Total Questions:</span> <strong>{Get(status, "Questions")}</strong></div>
        <div class='kv-line'><span>InnoDB Buffer Pool:</span> <strong>{Get(vars, "innodb_buffer_pool_size")} bytes</strong></div>
        <div class='kv-line'><span>Max Connections:</span> <strong>{Get(vars, "max_connections")}</strong></div>
    </fieldset>
</div>");
        }

        private static void RenderKeyValueTable(StringBuilder sb, string title, SortedDictionary<string, string> map, string filter)
        {
            string f = (filter ?? "").Trim();
            sb.Append($@"
<div class='section-header-row'>
    <div>
        <div class='section-title'>{WebApp.HtmlEncode(title)}</div>
        <div class='section-subtitle'>{map.Count:N0} entries</div>
    </div>
    <form method='get' class='inline-filter'>
        <input type='text' name='q' value='{WebApp.HtmlAttributeEncode(f)}' placeholder='Filter name...' />
        <button type='submit' class='btn-classic'><i class='fa-solid fa-filter' aria-hidden='true'></i>Filter</button>
    </form>
</div>
<div class='grid-scroll-wrap'>
<table class='classic-grid'>
    <thead><tr><th style='width:280px;'>Variable Name</th><th>Value</th></tr></thead>
    <tbody>");

            foreach (var kv in map)
            {
                if (!string.IsNullOrEmpty(f) && kv.Key.IndexOf(f, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                sb.Append($"<tr><td><code>{WebApp.HtmlEncode(kv.Key)}</code></td><td>{WebApp.HtmlEncode(kv.Value)}</td></tr>");
            }

            sb.Append("</tbody></table></div>");
        }

        private static void RenderQueryTable(StringBuilder sb, string title, obQueryResult res)
        {
            sb.Append($"<div class='section-header'><div class='section-title'>{WebApp.HtmlEncode(title)}</div></div>");
            if (!res.Success)
            {
                sb.Append($"<div class='status-box status-error'>{WebApp.HtmlEncode(res.ErrorMessage)}</div>");
                return;
            }

            sb.Append("<div class='grid-scroll-wrap'><table class='classic-grid'><thead><tr>");
            for (int c = 0; c < res.Columns.Count; c++)
                sb.Append($"<th>{WebApp.HtmlEncode(res.Columns[c])}</th>");
            sb.Append("</tr></thead><tbody>");

            for (int r = 0; r < res.Rows.Count; r++)
            {
                sb.Append("<tr>");
                for (int c = 0; c < res.Rows[r].Count; c++)
                {
                    if (res.NullFlags[r][c])
                        sb.Append("<td><span class='null-badge'>NULL</span></td>");
                    else
                        sb.Append($"<td>{WebApp.HtmlEncode(res.Rows[r][c])}</td>");
                }
                sb.Append("</tr>");
            }
            sb.Append("</tbody></table></div>");
        }
    }
}
