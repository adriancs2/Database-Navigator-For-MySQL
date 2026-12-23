use crate::config;
use crate::mysql_service::{self, ColumnDef, TableStructure};
use crate::web_util::{param, static_script, write_error, write_html, write_success, PageTemplate};
use rusthttp::utility::{html_attribute_encode, html_encode, url_encode};
use rusthttp::HttpContext;

pub fn handle_page(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        ctx.response.redirect("/connections");
        return;
    };

    let schema = param(ctx, "schema").trim().to_string();
    let table = param(ctx, "table").trim().to_string();
    let is_new = param(ctx, "mode").eq_ignore_ascii_case("new") || table.is_empty();

    let pt = PageTemplate {
        title: if is_new {
            "New Table - Table Editor".to_string()
        } else {
            format!("Table Editor: {table}")
        },
        body_class: "page-table-editor".to_string(),
        active_nav: "catalogs".to_string(),
        selected_schema: schema.clone(),
        extra_footer: static_script("/js/table-editor.js"),
    };

    let (structure, load_err) = if !is_new && !schema.is_empty() && !table.is_empty() {
        match mysql_service::get_table_structure(&active, &schema, &table) {
            Ok(ts) => (ts, None),
            Err(e) => (default_new_structure(&schema, &table), Some(e)),
        }
    } else {
        (default_new_structure(&schema, &table), None)
    };

    let mut sb = pt.render_header();
    sb.push_str(&format!(
        r#"
<div class='te-header-bar'>
    <div class='te-field'>
        <label for='te-table-name'>Table Name:</label>
        <input type='text' id='te-table-name' value='{}' placeholder='new_table' />
    </div>
    <div class='te-field'>
        <label>Database:</label>
        <input type='text' id='te-schema' value='{}' readonly />
    </div>
    <div class='te-field te-field-grow'>
        <label for='te-comment'>Comment:</label>
        <input type='text' id='te-comment' value='{}' />
    </div>
    <a href='/catalogs?schema={}' class='btn-classic'>Back to Catalogs</a>
</div>"#,
        html_attribute_encode(&structure.table_name),
        html_attribute_encode(&schema),
        html_attribute_encode(&structure.comment),
        url_encode(&schema),
    ));

    if let Some(err) = load_err {
        sb.push_str(&format!("<div class='status-box status-error'>{}</div>", html_encode(&err)));
    }

    sb.push_str(
        r#"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <button type='button' class='tab-btn active' data-tab='te-tab-cols'>Columns and Indices</button>
        <button type='button' class='tab-btn' data-tab='te-tab-opts'>Table Options</button>
        <button type='button' class='tab-btn' data-tab='te-tab-ddl'>SQL / DDL</button>
    </div>
    <div class='tab-body'>
        <div id='te-tab-cols' class='tab-pane active'>
            <div class='pane-toolbar'>
                <button type='button' id='btn-add-col' class='btn-classic'>+ Add Column</button>
                <button type='button' id='btn-preview-ddl' class='btn-classic'>Preview SQL</button>
                <button type='button' id='btn-apply-table' class='btn-classic btn-primary'>Apply Changes</button>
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
                    <tbody id='te-cols-body'>"#,
    );

    for c in &structure.columns {
        sb.push_str(&render_column_row(c));
    }

    sb.push_str(&format!(
        r#"
                    </tbody>
                </table>
            </div>

            <div class='sub-tabs mt-12'>
                <div class='tab-strip'>
                    <button type='button' class='tab-btn active' data-subtab='sub-indices'>Indices ({})</button>
                    <button type='button' class='tab-btn' data-subtab='sub-fks'>Foreign Keys ({})</button>
                </div>
                <div class='sub-tab-body'>
                    <div id='sub-indices' class='sub-pane active'>
                        <table class='classic-grid'>
                            <thead><tr><th>Index Name</th><th>Unique</th><th>Type</th><th>Columns</th></tr></thead>
                            <tbody>"#,
        structure.indices.len(),
        structure.foreign_keys.len()
    ));

    for idx in &structure.indices {
        sb.push_str(&format!(
            "<tr><td><span class='ico-index'></span>{}</td><td>{}</td><td>{}</td><td><code>{}</code></td></tr>",
            html_encode(&idx.index_name),
            if idx.non_unique { "No" } else { "Yes" },
            html_encode(&idx.index_type),
            html_encode(&idx.columns),
        ));
    }
    if structure.indices.is_empty() {
        sb.push_str("<tr><td colspan='4' class='empty-row'>No indices defined.</td></tr>");
    }

    sb.push_str(
        r#"
                            </tbody>
                        </table>
                    </div>
                    <div id='sub-fks' class='sub-pane'>
                        <table class='classic-grid'>
                            <thead><tr><th>Constraint</th><th>Column</th><th>References</th><th>On Update</th><th>On Delete</th></tr></thead>
                            <tbody>"#,
    );

    for fk in &structure.foreign_keys {
        sb.push_str(&format!(
            "<tr><td>{}</td><td><code>{}</code></td><td><code>{}.{}({})</code></td><td>{}</td><td>{}</td></tr>",
            html_encode(&fk.constraint_name),
            html_encode(&fk.column_name),
            html_encode(&fk.referenced_schema),
            html_encode(&fk.referenced_table),
            html_encode(&fk.referenced_column),
            html_encode(&fk.update_rule),
            html_encode(&fk.delete_rule),
        ));
    }
    if structure.foreign_keys.is_empty() {
        sb.push_str("<tr><td colspan='5' class='empty-row'>No foreign keys defined.</td></tr>");
    }

    sb.push_str(&format!(
        r#"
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
                            <option value='InnoDB' {}>InnoDB</option>
                            <option value='MyISAM' {}>MyISAM</option>
                            <option value='MEMORY' {}>MEMORY</option>
                        </select>
                    </div>
                    <div>
                        <label for='te-collation'>Collation:</label>
                        <input type='text' id='te-collation' value='{}' />
                    </div>
                </div>
            </fieldset>
        </div>

        <div id='te-tab-ddl' class='tab-pane'>
            <div class='pane-toolbar'>
                <span class='pane-title'>SHOW CREATE TABLE / Generated SQL</span>
                <button type='button' id='btn-exec-ddl' class='btn-classic btn-primary'>Execute SQL</button>
            </div>
            <textarea id='te-ddl-text' class='sql-textarea' rows='16'>{}</textarea>
            <div id='te-ddl-status' class='status-box mt-8' style='display:none;'></div>
        </div>
    </div>
</div>
<script>
const TE_IS_NEW = {};
const TE_ORIG_TABLE = {};
const TE_ORIG_COLS = {};
</script>"#,
        if structure.engine == "InnoDB" { "selected" } else { "" },
        if structure.engine == "MyISAM" { "selected" } else { "" },
        if structure.engine == "MEMORY" { "selected" } else { "" },
        html_attribute_encode(&structure.collation),
        html_encode(&structure.create_sql),
        if is_new { "true" } else { "false" },
        serde_json::to_string(&structure.table_name).unwrap_or_else(|_| "\"\"".to_string()),
        serde_json::to_string(&structure.columns).unwrap_or_else(|_| "[]".to_string()),
    ));

    sb.push_str(&pt.render_footer());
    write_html(ctx, &sb);
}

pub fn handle_api(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        write_error(ctx, "No active MySQL connection.", 400);
        return;
    };

    let action = param(ctx, "action").trim().to_ascii_lowercase();
    let schema = param(ctx, "schema").trim().to_string();
    let sql = param(ctx, "sql").trim().to_string();

    if action == "exec-ddl" {
        if sql.is_empty() {
            write_error(ctx, "SQL statement is empty.", 400);
            return;
        }
        match mysql_service::execute_non_query(
            &active,
            if schema.is_empty() { None } else { Some(schema.as_str()) },
            &sql,
        ) {
            Ok(aff) => write_success(
                ctx,
                &format!("DDL executed successfully (affected rows: {aff})."),
                serde_json::Value::Null,
            ),
            Err(e) => write_error(ctx, &e, 200),
        }
    } else {
        write_error(ctx, &format!("Unknown action: {action}"), 400);
    }
}

fn default_new_structure(schema: &str, table: &str) -> TableStructure {
    TableStructure {
        schema: schema.to_string(),
        table_name: table.to_string(),
        engine: "InnoDB".to_string(),
        collation: "utf8mb4_unicode_ci".to_string(),
        comment: String::new(),
        create_sql: String::new(),
        columns: vec![ColumnDef {
            name: "id".to_string(),
            column_type: "BIGINT".to_string(),
            data_type: "BIGINT".to_string(),
            not_null: true,
            auto_inc: true,
            unsigned: true,
            zerofill: false,
            binary: false,
            is_primary_key: true,
            default_value: None,
            comment: String::new(),
        }],
        indices: Vec::new(),
        foreign_keys: Vec::new(),
    }
}

fn render_column_row(c: &ColumnDef) -> String {
    let name_attr = html_attribute_encode(&c.name);
    let type_attr = html_attribute_encode(&c.column_type);
    let def_attr = html_attribute_encode(c.default_value.as_deref().unwrap_or(""));
    let cmt_attr = html_attribute_encode(&c.comment);

    format!(
        r#"
<tr data-orig-name='{name_attr}'>
    <td class='center'><input type='checkbox' class='col-pk' {} title='Primary Key' /></td>
    <td><input type='text' class='cell-input col-name' value='{name_attr}' /></td>
    <td><input type='text' class='cell-input col-type' value='{type_attr}' /></td>
    <td class='center'><input type='checkbox' class='col-nn' {} /></td>
    <td class='center'><input type='checkbox' class='col-ai' {} /></td>
    <td class='flags-cell'>
        <label><input type='checkbox' class='col-un' {} /> UN</label>
        <label><input type='checkbox' class='col-zf' {} /> ZF</label>
        <label><input type='checkbox' class='col-bin' {} /> BIN</label>
    </td>
    <td><input type='text' class='cell-input col-def' value='{def_attr}' placeholder='NULL' /></td>
    <td><input type='text' class='cell-input col-cmt' value='{cmt_attr}' /></td>
    <td class='center'><button type='button' class='btn-classic btn-xs btn-danger btn-del-col'>&times;</button></td>
</tr>"#,
        if c.is_primary_key { "checked" } else { "" },
        if c.not_null { "checked" } else { "" },
        if c.auto_inc { "checked" } else { "" },
        if c.unsigned { "checked" } else { "" },
        if c.zerofill { "checked" } else { "" },
        if c.binary { "checked" } else { "" },
    )
}
