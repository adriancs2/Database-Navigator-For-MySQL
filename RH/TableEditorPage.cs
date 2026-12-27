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
    /// Classic MySQL Table Editor screen: Columns and Indices, Table Options, Foreign Keys, and DDL.
    /// </summary>
    public static class TableEditorPage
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
            bool isNew = string.Equals(ApiHelper.Param("mode"), "new", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(table);

            var pt = new PageTemplate
            {
                Title = isNew ? "New Table - Table Editor" : $"Table Editor: {table}",
                BodyClass = "page-table-editor",
                ActiveNav = "catalogs",
                SelectedSchema = schema,
                ShowSchemataPane = true,
                ExtraFooterText = StaticAsset.Script("/assets/js/table-editor.js")
            };

            obTableStructure structure = new obTableStructure { Schema = schema, TableName = table };
            string loadError = null;
            if (!isNew && !string.IsNullOrEmpty(schema) && !string.IsNullOrEmpty(table))
            {
                try { structure = MySqlService.GetTableStructure(active, schema, table); }
                catch (Exception ex) { loadError = ex.Message; }
            }
            else
            {
                structure.Columns.Add(new obColumnDef
                {
                    Name = "id",
                    ColumnType = "BIGINT",
                    NotNull = true,
                    AutoInc = true,
                    Unsigned = true,
                    IsPrimaryKey = true
                });
            }

            string schemaEnc = WebApp.HtmlEncode(schema);
            string tableEnc = WebApp.HtmlAttributeEncode(structure.TableName);
            string commentEnc = WebApp.HtmlAttributeEncode(structure.Comment);

            var sb = new StringBuilder();
            sb.Append(pt.GenerateHtmlHeader());

            sb.Append($@"
<div class='te-header-bar'>
    <div class='te-field'>
        <label for='te-table-name'>Table Name:</label>
        <input type='text' id='te-table-name' value='{tableEnc}' placeholder='new_table' />
    </div>
    <div class='te-field'>
        <label>Database:</label>
        <input type='text' id='te-schema' value='{WebApp.HtmlAttributeEncode(schema)}' readonly />
    </div>
    <div class='te-field te-field-grow'>
        <label for='te-comment'>Comment:</label>
        <input type='text' id='te-comment' value='{commentEnc}' />
    </div>
    <a href='/catalogs?schema={WebApp.UrlEncode(schema)}' class='btn-classic'><i class='fa-solid fa-arrow-left' aria-hidden='true'></i>Back to Catalogs</a>
</div>");

            if (loadError != null)
            {
                sb.Append($"<div class='status-box status-error'>{WebApp.HtmlEncode(loadError)}</div>");
            }

            sb.Append($@"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <button type='button' class='tab-btn active' data-tab='te-tab-cols'>Columns and Indices</button>
        <button type='button' class='tab-btn' data-tab='te-tab-opts'>Table Options</button>
        <button type='button' class='tab-btn' data-tab='te-tab-ddl'>SQL / DDL</button>
    </div>
    <div class='tab-body'>
        <div id='te-tab-cols' class='tab-pane active'>
            <div class='pane-toolbar'>
                <button type='button' id='btn-add-col' class='btn-classic'><i class='fa-solid fa-plus' aria-hidden='true'></i>Add Column</button>
                <button type='button' id='btn-preview-ddl' class='btn-classic'><i class='fa-solid fa-eye' aria-hidden='true'></i>Preview SQL</button>
                <button type='button' id='btn-apply-table' class='btn-classic btn-primary'><i class='fa-solid fa-check' aria-hidden='true'></i>Apply Changes</button>
            </div>
            <div class='grid-scroll-wrap te-cols-wrap'>
                <table class='classic-grid te-grid' id='te-cols-table'>
                    <thead>
                        <tr>
                            <th style='width:28px;'>PK</th>
                            <th style='width:180px;'>Column Name</th>
                            <th style='width:140px;'>Datatype</th>
                            <th style='width:46px;' class='center'>NOT NULL</th>
                            <th style='width:46px;' class='center'>AUTO INC</th>
                            <th style='width:175px;'>Flags</th>
                            <th style='width:120px;'>Default Value</th>
                            <th>Comment</th>
                            <th style='width:52px;'></th>
                        </tr>
                    </thead>
                    <tbody id='te-cols-body'>");

            for (int i = 0; i < structure.Columns.Count; i++)
            {
                var c = structure.Columns[i];
                sb.Append(RenderColumnRow(c));
            }

            sb.Append($@"
                    </tbody>
                </table>
            </div>

            <div class='sub-tabs mt-12'>
                <div class='tab-strip'>
                    <button type='button' class='tab-btn active' data-subtab='sub-indices'>Indices ({structure.Indices.Count})</button>
                    <button type='button' class='tab-btn' data-subtab='sub-fks'>Foreign Keys ({structure.ForeignKeys.Count})</button>
                </div>
                <div class='sub-tab-body'>
                    <div id='sub-indices' class='sub-pane active'>
                        <table class='classic-grid'>
                            <thead><tr><th>Index Name</th><th>Unique</th><th>Type</th><th>Columns</th></tr></thead>
                            <tbody>");

            for (int i = 0; i < structure.Indices.Count; i++)
            {
                var idx = structure.Indices[i];
                sb.Append($@"
                                <tr>
                                    <td><i class='fa-solid fa-list-ol ico-index' aria-hidden='true'></i>{WebApp.HtmlEncode(idx.IndexName)}</td>
                                    <td>{(idx.NonUnique ? "No" : "Yes")}</td>
                                    <td>{WebApp.HtmlEncode(idx.IndexType)}</td>
                                    <td><code>{WebApp.HtmlEncode(idx.Columns)}</code></td>
                                </tr>");
            }
            if (structure.Indices.Count == 0)
                sb.Append("<tr><td colspan='4' class='empty-row'>No indices defined.</td></tr>");

            sb.Append(@"
                            </tbody>
                        </table>
                    </div>
                    <div id='sub-fks' class='sub-pane'>
                        <table class='classic-grid'>
                            <thead><tr><th>Constraint</th><th>Column</th><th>References</th><th>On Update</th><th>On Delete</th></tr></thead>
                            <tbody>");

            for (int i = 0; i < structure.ForeignKeys.Count; i++)
            {
                var fk = structure.ForeignKeys[i];
                sb.Append($@"
                                <tr>
                                    <td>{WebApp.HtmlEncode(fk.ConstraintName)}</td>
                                    <td><code>{WebApp.HtmlEncode(fk.ColumnName)}</code></td>
                                    <td><code>{WebApp.HtmlEncode(fk.ReferencedSchema)}.{WebApp.HtmlEncode(fk.ReferencedTable)}({WebApp.HtmlEncode(fk.ReferencedColumn)})</code></td>
                                    <td>{WebApp.HtmlEncode(fk.UpdateRule)}</td>
                                    <td>{WebApp.HtmlEncode(fk.DeleteRule)}</td>
                                </tr>");
            }
            if (structure.ForeignKeys.Count == 0)
                sb.Append("<tr><td colspan='5' class='empty-row'>No foreign keys defined.</td></tr>");

            sb.Append($@"
                            </tbody>
                        </table>
                    </div>
                </div>
            </div>
        </div>

        <div id='te-tab-opts' class='tab-pane'>
            <fieldset class='classic-fieldset'>
                <legend>Storage Engine &amp; Collation</legend>
                <div class='form-row form-row-2'>
                    <div>
                        <label for='te-engine'>Storage Engine:</label>
                        <select id='te-engine'>
                            <option value='InnoDB' {(structure.Engine == "InnoDB" ? "selected" : "")}>InnoDB</option>
                            <option value='MyISAM' {(structure.Engine == "MyISAM" ? "selected" : "")}>MyISAM</option>
                            <option value='MEMORY' {(structure.Engine == "MEMORY" ? "selected" : "")}>MEMORY</option>
                        </select>
                    </div>
                    <div>
                        <label for='te-collation'>Collation:</label>
                        <input type='text' id='te-collation' value='{WebApp.HtmlAttributeEncode(structure.Collation)}' />
                    </div>
                </div>
            </fieldset>
        </div>

        <div id='te-tab-ddl' class='tab-pane'>
            <div class='pane-toolbar'>
                <span class='pane-title'>SHOW CREATE TABLE / Generated SQL</span>
                <button type='button' id='btn-exec-ddl' class='btn-classic btn-primary'><i class='fa-solid fa-play' aria-hidden='true'></i>Execute SQL</button>
            </div>
            <textarea id='te-ddl-text' class='sql-textarea' rows='16'>{WebApp.HtmlEncode(structure.CreateSql)}</textarea>
            <div id='te-ddl-status' class='status-box mt-8' style='display:none;'></div>
        </div>
    </div>
</div>
<script>
const TE_IS_NEW = {(isNew ? "true" : "false")};
const TE_ORIG_TABLE = {ApiHelper.ToJs(structure.TableName)};
const TE_ORIG_COLS = {ApiHelper.ToJs(structure.Columns)};
</script>");

            sb.Append(pt.GenerateHtmlFooter());
            ApiHelper.WriteHtml(sb.ToString());
        }

        private static string RenderColumnRow(obColumnDef c)
        {
            string nameAttr = WebApp.HtmlAttributeEncode(c.Name);
            string typeAttr = WebApp.HtmlAttributeEncode(c.ColumnType);
            string defAttr = WebApp.HtmlAttributeEncode(c.DefaultValue ?? "");
            string cmtAttr = WebApp.HtmlAttributeEncode(c.Comment ?? "");

            return $@"
                        <tr data-orig-name='{nameAttr}'>
                            <td class='center'><input type='checkbox' class='col-pk' {(c.IsPrimaryKey ? "checked" : "")} title='Primary Key' /></td>
                            <td><input type='text' class='cell-input col-name' value='{nameAttr}' /></td>
                            <td><input type='text' class='cell-input col-type' value='{typeAttr}' /></td>
                            <td class='center'><input type='checkbox' class='col-nn' {(c.NotNull ? "checked" : "")} /></td>
                            <td class='center'><input type='checkbox' class='col-ai' {(c.AutoInc ? "checked" : "")} /></td>
                            <td class='flags-cell'>
                                <label><input type='checkbox' class='col-un' {(c.Unsigned ? "checked" : "")} /> UN</label>
                                <label><input type='checkbox' class='col-zf' {(c.Zerofill ? "checked" : "")} /> ZF</label>
                                <label><input type='checkbox' class='col-bin' {(c.Binary ? "checked" : "")} /> BIN</label>
                            </td>
                            <td><input type='text' class='cell-input col-def' value='{defAttr}' placeholder='NULL' /></td>
                            <td><input type='text' class='cell-input col-cmt' value='{cmtAttr}' /></td>
                            <td class='center'><button type='button' class='btn-classic btn-xs btn-danger btn-del-col' title='Remove column' aria-label='Remove column'><i class='fa-solid fa-xmark' aria-hidden='true'></i></button></td>
                        </tr>";
        }
    }
}
