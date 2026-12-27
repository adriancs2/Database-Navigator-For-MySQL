using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>
    /// Master HTML shell modeled after the classic MySQL Administrator layout:
    /// top bar, left navigation + searchable Schemata list, and right content pane.
    /// </summary>
    public class PageTemplate
    {
        public string Title { get; set; } = "Database Navigator for MySQL";
        public string BodyClass { get; set; } = "";
        public string ActiveNav { get; set; } = "catalogs";
        public string SelectedSchema { get; set; } = "";
        public bool ShowSchemataPane { get; set; } = true;
        public string ExtraHeaderText { get; set; } = "";
        public string ExtraFooterText { get; set; } = "";

        public string GenerateHtmlHeader()
        {
            var active = ConnectionConfigStore.GetActive();
            var allProfiles = ConnectionConfigStore.GetAll();

            List<string> schemas = new List<string>();
            string schemaError = null;
            if (ShowSchemataPane && active != null)
            {
                try { schemas = MySqlService.GetDatabases(active); }
                catch (Exception ex) { schemaError = ex.Message; }
            }

            string titleEnc = WebApp.HtmlEncode(Title);
            string bodyClsEnc = WebApp.HtmlAttributeEncode(BodyClass);

            var sb = new StringBuilder();
            sb.Append($@"<!DOCTYPE html>
<html lang='en'>
<head>
    <meta charset='utf-8' />
    <meta name='viewport' content='width=device-width, initial-scale=1' />
    <title>{titleEnc}</title>
    {StaticAsset.Css("/assets/fontawesome/css/all.min.css")}
    {StaticAsset.Css("/assets/css/site.css")}
    {ExtraHeaderText}
</head>
<body class='{bodyClsEnc}'>
<div class='app-shell'>
    <header class='top-menubar'>
        <div class='menu-left'>
            <a href='/connections' class='menu-item'>Connections</a>
            <a href='/catalogs' class='menu-item'>Catalogs</a>
            <a href='/query' class='menu-item'>Query Browser</a>
            <a href='/backup' class='menu-item'>Backup</a>
            <a href='/restore' class='menu-item'>Restore</a>
            <a href='/server-info' class='menu-item'>Server Info</a>
        </div>
        <div class='menu-right'>
            <span class='conn-label'><i class='fa-solid fa-plug' aria-hidden='true'></i>Connection:</span>
            <select id='global-conn-select' class='conn-select' aria-label='Active MySQL Connection'>");

            if (allProfiles.Count == 0)
            {
                sb.Append(@"
                <option value=''>-- No Saved Connections --</option>");
            }
            else
            {
                for (int i = 0; i < allProfiles.Count; i++)
                {
                    var p = allProfiles[i];
                    string sel = (active != null && string.Equals(active.Id, p.Id, StringComparison.OrdinalIgnoreCase)) ? " selected" : "";
                    string pId = WebApp.HtmlAttributeEncode(p.Id);
                    string pText = WebApp.HtmlEncode($"{p.Name} ({p.DisplayAddress})");
                    sb.Append($@"
                <option value='{pId}'{sel}>{pText}</option>");
                }
            }

            sb.Append($@"
            </select>
            <a href='/connections' class='btn-classic btn-sm'>Manage...</a>
        </div>
    </header>

    <div class='app-body'>
        <aside class='left-sidebar'>
            <nav class='nav-panel' aria-label='Main Navigation'>
                {NavItem("connections", "/connections", "Server Connections", "fa-key")}
                {NavItem("server-info", "/server-info", "Server Information", "fa-server")}
                {NavItem("variables", "/variables", "Startup Variables", "fa-sliders")}
                {NavItem("users", "/users", "User Administration", "fa-users-gear")}
                {NavItem("processlist", "/processlist", "Active Threads", "fa-list-check")}
                {NavItem("health", "/health", "Health & Status", "fa-heart-pulse")}
                {NavItem("backup", "/backup", "Backup", "fa-download")}
                {NavItem("restore", "/restore", "Restore", "fa-upload")}
                {NavItem("catalogs", "/catalogs", "Catalogs", "fa-database")}
                {NavItem("query", "/query", "Query Browser", "fa-terminal")}
            </nav>");

            if (ShowSchemataPane)
            {
                sb.Append(@"
            <div class='schemata-panel'>
                <div class='panel-caption'>Schemata</div>
                <div class='search-box'>
                    <input type='text' id='sidebar-schema-filter' placeholder='Filter schemata...' autocomplete='off' />
                </div>
                <div class='schemata-list' id='sidebar-schemata-list'>");

                if (active == null)
                {
                    sb.Append(@"
                    <div class='empty-hint'>No connection selected.<br><a href='/connections'>Configure a server</a></div>");
                }
                else if (schemaError != null)
                {
                    string errEnc = WebApp.HtmlEncode(schemaError);
                    sb.Append($@"
                    <div class='empty-hint error-text'>{errEnc}</div>");
                }
                else
                {
                    string targetBase = ActiveNav == "query" ? "/query?schema=" : "/catalogs?schema=";
                    for (int i = 0; i < schemas.Count; i++)
                    {
                        string s = schemas[i];
                        bool isSel = string.Equals(s, SelectedSchema, StringComparison.OrdinalIgnoreCase);
                        string cls = isSel ? "schema-item active" : "schema-item";
                        string sEnc = WebApp.HtmlEncode(s);
                        string sUrl = targetBase + WebApp.UrlEncode(s);
                        sb.Append($@"
                    <a href='{sUrl}' class='{cls}' data-schema='{WebApp.HtmlAttributeEncode(s.ToLowerInvariant())}'>
                        <i class='fa-solid fa-database ico-db' aria-hidden='true'></i><span class='schema-name'>{sEnc}</span>
                    </a>");
                    }
                }

                sb.Append(@"
                </div>
            </div>");
            }

            sb.Append($@"
        </aside>
        <main class='main-workspace'>
            <div id='toast-container' class='toast-container'></div>");

            return sb.ToString();
        }

        public string GenerateHtmlFooter()
        {
            return $@"
        </main>
    </div>
</div>
<dialog id='app-dialog' class='app-dialog' aria-labelledby='app-dialog-title'>
    <form method='dialog'>
        <div id='app-dialog-title' class='app-dialog-title'></div>
        <div id='app-dialog-body' class='app-dialog-body'></div>
        <input type='text' id='app-dialog-input' class='app-dialog-input' autocomplete='off' aria-labelledby='app-dialog-body' />
        <div class='app-dialog-actions'>
            <button type='submit' value='ok' id='app-dialog-ok' class='btn-classic btn-primary'>OK</button>
            <button type='submit' value='cancel' class='btn-classic' formnovalidate>Cancel</button>
        </div>
    </form>
</dialog>
{StaticAsset.Script("/assets/js/site.js")}
{ExtraFooterText}
</body>
</html>";
        }

        private string NavItem(string key, string href, string label, string icon)
        {
            string cls = string.Equals(ActiveNav, key, StringComparison.OrdinalIgnoreCase) ? "nav-item active" : "nav-item";
            return $"<a href='{href}' class='{cls}'><i class='fa-solid {icon} nav-ico nav-{key}' aria-hidden='true'></i><span>{WebApp.HtmlEncode(label)}</span></a>";
        }
    }
}
