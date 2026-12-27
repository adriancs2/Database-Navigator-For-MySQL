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
    /// Classic MySQL Administrator Catalogs view:
    /// Schema Tables (with inline Data Length / Index Length bars + summary footer),
    /// Schema Indices, Views, and Stored Procedures.
    /// </summary>
    public static class CatalogsPage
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
            string tab = ApiHelper.Param("tab", "tables").Trim().ToLowerInvariant();

            if (string.IsNullOrEmpty(schema))
            {
                if (!string.IsNullOrEmpty(active.DefaultDatabase))
                    schema = active.DefaultDatabase;
                else
                {
                    try
                    {
                        var dbs = MySqlService.GetDatabases(active);
                        for (int i = 0; i < dbs.Count; i++)
                        {
                            string d = dbs[i].ToLowerInvariant();
                            if (d != "information_schema" && d != "performance_schema" && d != "mysql" && d != "sys")
                            {
                                schema = dbs[i];
                                break;
                            }
                        }
                        if (string.IsNullOrEmpty(schema) && dbs.Count > 0)
                            schema = dbs[0];
                    }
                    catch { }
                }
            }

            var pt = new PageTemplate
            {
                Title = string.IsNullOrEmpty(schema) ? "Catalogs - Database Navigator" : $"Catalogs: {schema} - Database Navigator",
                BodyClass = "page-catalogs",
                ActiveNav = "catalogs",
                SelectedSchema = schema,
                ShowSchemataPane = true,
                ExtraFooterText = StaticAsset.Script("/assets/js/catalogs.js")
            };

            string schemaEnc = WebApp.HtmlEncode(schema);
            string schemaUrl = WebApp.UrlEncode(schema);

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append($@"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <a href='/catalogs?schema={schemaUrl}&amp;tab=tables' class='tab-btn {(tab == "tables" ? "active" : "")}'>Schema Tables</a>
        <a href='/catalogs?schema={schemaUrl}&amp;tab=indices' class='tab-btn {(tab == "indices" ? "active" : "")}'>Schema Indices</a>
        <a href='/catalogs?schema={schemaUrl}&amp;tab=views' class='tab-btn {(tab == "views" ? "active" : "")}'>Views</a>
        <a href='/catalogs?schema={schemaUrl}&amp;tab=routines' class='tab-btn {(tab == "routines" ? "active" : "")}'>Stored procedures</a>
    </div>
    <div class='tab-body'>
        <div class='section-header-row'>
            <div>
                <div class='section-title'>{schemaEnc}</div>
                <div class='section-subtitle'>All {WebApp.HtmlEncode(tab)} of the {schemaEnc} schema</div>
            </div>
            <div class='header-actions'>
                <button type='button' class='btn-classic' id='btn-create-schema'><i class='fa-solid fa-plus' aria-hidden='true'></i>Create Schema</button>
                <a href='/table-editor?schema={schemaUrl}&amp;mode=new' class='btn-classic'><i class='fa-solid fa-plus' aria-hidden='true'></i>Create Table</a>
                <a href='/query?schema={schemaUrl}' class='btn-classic'><i class='fa-solid fa-terminal' aria-hidden='true'></i>Open Query Browser</a>
            </div>
        </div>");

            try
            {
                if (string.IsNullOrEmpty(schema))
                {
                    sb.Append("<div class='empty-box'>Select a schema from the Schemata list on the left.</div>");
                }
                else if (tab == "indices")
                {
                    sb.Append(RenderIndicesTab(active, schema));
                }
                else if (tab == "views")
                {
                    sb.Append(RenderViewsTab(active, schema));
                }
                else if (tab == "routines")
                {
                    sb.Append(RenderRoutinesTab(active, schema));
                }
                else
                {
                    sb.Append(RenderTablesTab(active, schema));
                }
            }
            catch (Exception ex)
            {
                sb.Append($"<div class='status-box status-error'>{WebApp.HtmlEncode(ex.Message)}</div>");
            }

            sb.Append($@"
    </div>
</div>
<script>
const CURRENT_SCHEMA = {ApiHelper.ToJs(schema)};
</script>");

            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }

        private static string RenderTablesTab(obConnectionProfile active, string schema)
        {
            var tables = MySqlService.GetTablesWithStats(active, schema);

            long totalRows = 0;
            long totalData = 0;
            long totalIndex = 0;
            long maxData = 1;
            long maxIndex = 1;

            for (int i = 0; i < tables.Count; i++)
            {
                totalRows += tables[i].Rows;
                totalData += tables[i].DataLength;
                totalIndex += tables[i].IndexLength;
                if (tables[i].DataLength > maxData) maxData = tables[i].DataLength;
                if (tables[i].IndexLength > maxIndex) maxIndex = tables[i].IndexLength;
            }

            string schemaUrl = WebApp.UrlEncode(schema);
            var sb = new StringBuilder();
            sb.Append(@"
        <div class='grid-scroll-wrap'>
            <table class='classic-grid' id='catalog-tables-grid'>
                <thead>
                    <tr>
                        <th>Table Name</th>
                        <th style='width:85px;'>Engine</th>
                        <th style='width:80px;' class='num'>Rows</th>
                        <th style='width:120px;'>Data length</th>
                        <th style='width:120px;'>Index length</th>
                        <th style='width:135px;'>Update time</th>
                        <th style='width:210px;'>Actions</th>
                    </tr>
                </thead>
                <tbody>");

            for (int i = 0; i < tables.Count; i++)
            {
                var t = tables[i];
                string tEnc = WebApp.HtmlEncode(t.TableName);
                string tAttr = WebApp.HtmlAttributeEncode(t.TableName);
                string tUrl = WebApp.UrlEncode(t.TableName);
                int dataPct = (int)Math.Round(t.DataLength * 100.0 / maxData);
                int idxPct = (int)Math.Round(t.IndexLength * 100.0 / maxIndex);
                if (t.DataLength > 0 && dataPct < 2) dataPct = 2;
                if (t.IndexLength > 0 && idxPct < 2) idxPct = 2;

                sb.Append($@"
                    <tr data-table='{tAttr}'>
                        <td><i class='fa-solid fa-table ico-table' aria-hidden='true'></i><a href='/table-editor?schema={schemaUrl}&amp;table={tUrl}' class='tbl-link'>{tEnc}</a></td>
                        <td>{WebApp.HtmlEncode(t.Engine)}</td>
                        <td class='num'>{t.Rows:N0}</td>
                        <td>
                            <div class='bar-cell'>
                                <div class='bar-fill bar-data' style='width:{dataPct}%'></div>
                                <span class='bar-text'>{MySqlCliService.FormatBytes(t.DataLength)}</span>
                            </div>
                        </td>
                        <td>
                            <div class='bar-cell'>
                                <div class='bar-fill bar-index' style='width:{idxPct}%'></div>
                                <span class='bar-text'>{MySqlCliService.FormatBytes(t.IndexLength)}</span>
                            </div>
                        </td>
                        <td>{WebApp.HtmlEncode(t.UpdateTime)}</td>
                        <td class='row-actions'>
                            <a href='/query?schema={schemaUrl}&amp;table={tUrl}' class='btn-classic btn-xs'><i class='fa-solid fa-magnifying-glass' aria-hidden='true'></i>Browse</a>
                            <a href='/table-editor?schema={schemaUrl}&amp;table={tUrl}' class='btn-classic btn-xs'><i class='fa-solid fa-pen' aria-hidden='true'></i>Edit</a>
                            <button type='button' class='btn-classic btn-xs btn-tbl-truncate' data-table='{tAttr}'><i class='fa-solid fa-eraser' aria-hidden='true'></i>Truncate</button>
                            <button type='button' class='btn-classic btn-xs btn-danger btn-tbl-drop' data-table='{tAttr}'><i class='fa-solid fa-trash' aria-hidden='true'></i>Drop</button>
                        </td>
                    </tr>");
            }

            if (tables.Count == 0)
            {
                sb.Append(@"
                    <tr><td colspan='7' class='empty-row'>No tables in this schema.</td></tr>");
            }

            sb.Append($@"
                </tbody>
            </table>
        </div>
        <div class='summary-footer'>
            <div class='summary-box'><span>Num. of Tables:</span> <strong>{tables.Count:N0}</strong></div>
            <div class='summary-spacer'></div>
            <div class='summary-box'><span>Rows:</span> <strong>{totalRows:N0}</strong></div>
            <div class='summary-box'><span>Data Len:</span> <strong>{MySqlCliService.FormatBytes(totalData)}</strong></div>
            <div class='summary-box'><span>Index Len:</span> <strong>{MySqlCliService.FormatBytes(totalIndex)}</strong></div>
        </div>");

            return sb.ToString();
        }

        private static string RenderIndicesTab(obConnectionProfile active, string schema)
        {
            var indices = MySqlService.GetSchemaIndices(active, schema);
            var sb = new StringBuilder();
            sb.Append(@"
        <div class='grid-scroll-wrap'>
            <table class='classic-grid'>
                <thead>
                    <tr>
                        <th>Table</th>
                        <th>Index Name</th>
                        <th>Unique</th>
                        <th>Type</th>
                        <th>Columns</th>
                    </tr>
                </thead>
                <tbody>");

            for (int i = 0; i < indices.Count; i++)
            {
                var idx = indices[i];
                sb.Append($@"
                    <tr>
                        <td>{WebApp.HtmlEncode(idx.TableName)}</td>
                        <td><i class='fa-solid fa-list-ol ico-index' aria-hidden='true'></i>{WebApp.HtmlEncode(idx.IndexName)}</td>
                        <td>{(idx.NonUnique ? "No" : "Yes")}</td>
                        <td>{WebApp.HtmlEncode(idx.IndexType)}</td>
                        <td><code>{WebApp.HtmlEncode(idx.Columns)}</code></td>
                    </tr>");
            }
            if (indices.Count == 0)
                sb.Append("<tr><td colspan='5' class='empty-row'>No indices found.</td></tr>");

            sb.Append("</tbody></table></div>");
            return sb.ToString();
        }

        private static string RenderViewsTab(obConnectionProfile active, string schema)
        {
            var views = MySqlService.GetViews(active, schema);
            string schemaUrl = WebApp.UrlEncode(schema);
            var sb = new StringBuilder();
            sb.Append(@"
        <div class='grid-scroll-wrap'>
            <table class='classic-grid'>
                <thead>
                    <tr>
                        <th>View Name</th>
                        <th>Definer</th>
                        <th>Security</th>
                        <th>Updatable</th>
                        <th>Actions</th>
                    </tr>
                </thead>
                <tbody>");

            for (int i = 0; i < views.Count; i++)
            {
                var v = views[i];
                sb.Append($@"
                    <tr>
                        <td>{WebApp.HtmlEncode(v.ViewName)}</td>
                        <td>{WebApp.HtmlEncode(v.Definer)}</td>
                        <td>{WebApp.HtmlEncode(v.SecurityType)}</td>
                        <td>{WebApp.HtmlEncode(v.IsUpdatable)}</td>
                        <td><a href='/query?schema={schemaUrl}&amp;table={WebApp.UrlEncode(v.ViewName)}' class='btn-classic btn-xs'>Select</a></td>
                    </tr>");
            }
            if (views.Count == 0)
                sb.Append("<tr><td colspan='5' class='empty-row'>No views in this schema.</td></tr>");

            sb.Append("</tbody></table></div>");
            return sb.ToString();
        }

        private static string RenderRoutinesTab(obConnectionProfile active, string schema)
        {
            var routines = MySqlService.GetRoutines(active, schema);
            var sb = new StringBuilder();
            sb.Append(@"
        <div class='grid-scroll-wrap'>
            <table class='classic-grid'>
                <thead>
                    <tr>
                        <th>Routine Name</th>
                        <th>Type</th>
                        <th>Definer</th>
                        <th>Created</th>
                        <th>Last Altered</th>
                    </tr>
                </thead>
                <tbody>");

            for (int i = 0; i < routines.Count; i++)
            {
                var r = routines[i];
                sb.Append($@"
                    <tr>
                        <td>{WebApp.HtmlEncode(r.RoutineName)}</td>
                        <td>{WebApp.HtmlEncode(r.RoutineType)}</td>
                        <td>{WebApp.HtmlEncode(r.Definer)}</td>
                        <td>{WebApp.HtmlEncode(r.Created)}</td>
                        <td>{WebApp.HtmlEncode(r.Modified)}</td>
                    </tr>");
            }
            if (routines.Count == 0)
                sb.Append("<tr><td colspan='5' class='empty-row'>No stored procedures or functions in this schema.</td></tr>");

            sb.Append("</tbody></table></div>");
            return sb.ToString();
        }
    }
}
