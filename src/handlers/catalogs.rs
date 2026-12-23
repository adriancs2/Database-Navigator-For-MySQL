use crate::config::{self, ConnectionProfile};
use crate::mysql_cli::format_bytes;
use crate::mysql_service::{self, escape_identifier};
use crate::web_util::{
    fmt_num, param, param_or, static_script, write_error, write_html, write_success, PageTemplate,
};
use rusthttp::utility::{html_attribute_encode, html_encode, url_encode};
use rusthttp::HttpContext;

pub fn handle_page(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        ctx.response.redirect("/connections");
        return;
    };

    let mut schema = param(ctx, "schema").trim().to_string();
    let tab = param_or(ctx, "tab", "tables").trim().to_ascii_lowercase();

    if schema.is_empty() {
        if !active.default_database.trim().is_empty() {
            schema = active.default_database.clone();
        } else if let Ok(dbs) = mysql_service::get_databases(&active) {
            schema = dbs
                .iter()
                .find(|d| {
                    let l = d.to_ascii_lowercase();
                    l != "information_schema" && l != "performance_schema" && l != "mysql" && l != "sys"
                })
                .or_else(|| dbs.first())
                .cloned()
                .unwrap_or_default();
        }
    }

    let pt = PageTemplate {
        title: if schema.is_empty() {
            "Catalogs - Database Navigator".to_string()
        } else {
            format!("Catalogs: {schema} - Database Navigator")
        },
        body_class: "page-catalogs".to_string(),
        active_nav: "catalogs".to_string(),
        selected_schema: schema.clone(),
        extra_footer: static_script("/js/catalogs.js"),
    };

    let schema_enc = html_encode(&schema);
    let schema_url = url_encode(&schema);

    let mut sb = pt.render_header();
    sb.push_str(&format!(
        r#"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <a href='/catalogs?schema={schema_url}&amp;tab=tables' class='tab-btn {}'>Schema Tables</a>
        <a href='/catalogs?schema={schema_url}&amp;tab=indices' class='tab-btn {}'>Schema Indices</a>
        <a href='/catalogs?schema={schema_url}&amp;tab=views' class='tab-btn {}'>Views</a>
        <a href='/catalogs?schema={schema_url}&amp;tab=routines' class='tab-btn {}'>Stored procedures</a>
    </div>
    <div class='tab-body'>
        <div class='section-header-row'>
            <div>
                <div class='section-title'>{schema_enc}</div>
                <div class='section-subtitle'>All {} of the {schema_enc} schema</div>
            </div>
            <div class='header-actions'>
                <button type='button' class='btn-classic' id='btn-create-schema'>+ Create Schema</button>
                <a href='/table-editor?schema={schema_url}&amp;mode=new' class='btn-classic'>+ Create Table</a>
                <a href='/query?schema={schema_url}' class='btn-classic'>Open Query Browser</a>
            </div>
        </div>"#,
        if tab == "tables" { "active" } else { "" },
        if tab == "indices" { "active" } else { "" },
        if tab == "views" { "active" } else { "" },
        if tab == "routines" { "active" } else { "" },
        html_encode(&tab),
    ));

    if schema.is_empty() {
        sb.push_str("<div class='empty-box'>Select a schema from the Schemata list on the left.</div>");
    } else {
        let body = match tab.as_str() {
            "indices" => render_indices_tab(&active, &schema),
            "views" => render_views_tab(&active, &schema),
            "routines" => render_routines_tab(&active, &schema),
            _ => render_tables_tab(&active, &schema),
        };
        match body {
            Ok(html) => sb.push_str(&html),
            Err(e) => sb.push_str(&format!("<div class='status-box status-error'>{}</div>", html_encode(&e))),
        }
    }

    sb.push_str(&format!(
        r#"
    </div>
</div>
<script>
const CURRENT_SCHEMA = {};
</script>"#,
        serde_json::to_string(&schema).unwrap_or_else(|_| "\"\"".to_string())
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
    let table = param(ctx, "table").trim().to_string();

    match action.as_str() {
        "create-schema" => {
            if schema.is_empty() {
                write_error(ctx, "Schema name is required.", 400);
                return;
            }
            let sql = format!(
                "CREATE DATABASE `{}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci",
                escape_identifier(&schema)
            );
            match mysql_service::execute_non_query(&active, None, &sql) {
                Ok(_) => write_success(ctx, &format!("Schema '{schema}' created."), serde_json::Value::Null),
                Err(e) => write_error(ctx, &e, 200),
            }
        }
        "truncate-table" => {
            if schema.is_empty() || table.is_empty() {
                write_error(ctx, "Schema and table are required.", 400);
                return;
            }
            let sql = format!(
                "TRUNCATE TABLE `{}`.`{}`",
                escape_identifier(&schema),
                escape_identifier(&table)
            );
            match mysql_service::execute_non_query(&active, Some(&schema), &sql) {
                Ok(_) => write_success(ctx, &format!("Table '{table}' truncated."), serde_json::Value::Null),
                Err(e) => write_error(ctx, &e, 200),
            }
        }
        "drop-table" => {
            if schema.is_empty() || table.is_empty() {
                write_error(ctx, "Schema and table are required.", 400);
                return;
            }
            let sql = format!(
                "DROP TABLE `{}`.`{}`",
                escape_identifier(&schema),
                escape_identifier(&table)
            );
            match mysql_service::execute_non_query(&active, Some(&schema), &sql) {
                Ok(_) => write_success(ctx, &format!("Table '{table}' dropped."), serde_json::Value::Null),
                Err(e) => write_error(ctx, &e, 200),
            }
        }
        _ => write_error(ctx, &format!("Unknown action: {action}"), 400),
    }
}

fn render_tables_tab(active: &ConnectionProfile, schema: &str) -> Result<String, String> {
    let tables = mysql_service::get_tables_with_stats(active, schema)?;
    let mut total_rows = 0u64;
    let mut total_data = 0u64;
    let mut total_idx = 0u64;
    let mut max_data = 1u64;
    let mut max_idx = 1u64;

    for t in &tables {
        total_rows += t.rows;
        total_data += t.data_length;
        total_idx += t.index_length;
        if t.data_length > max_data { max_data = t.data_length; }
        if t.index_length > max_idx { max_idx = t.index_length; }
    }

    let schema_url = url_encode(schema);
    let mut sb = String::from(
        r#"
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
                <tbody>"#,
    );

    for t in &tables {
        let t_enc = html_encode(&t.table_name);
        let t_attr = html_attribute_encode(&t.table_name);
        let t_url = url_encode(&t.table_name);
        let mut d_pct = ((t.data_length as f64) * 100.0 / (max_data as f64)).round() as u32;
        let mut i_pct = ((t.index_length as f64) * 100.0 / (max_idx as f64)).round() as u32;
        if t.data_length > 0 && d_pct < 2 { d_pct = 2; }
        if t.index_length > 0 && i_pct < 2 { i_pct = 2; }

        sb.push_str(&format!(
            r#"
                    <tr data-table='{t_attr}'>
                        <td><span class='ico-table'></span><a href='/table-editor?schema={schema_url}&amp;table={t_url}' class='tbl-link'>{t_enc}</a></td>
                        <td>{}</td>
                        <td class='num'>{}</td>
                        <td><div class='bar-cell'><div class='bar-fill bar-data' style='width:{d_pct}%'></div><span class='bar-text'>{}</span></div></td>
                        <td><div class='bar-cell'><div class='bar-fill bar-index' style='width:{i_pct}%'></div><span class='bar-text'>{}</span></div></td>
                        <td>{}</td>
                        <td class='row-actions'>
                            <a href='/query?schema={schema_url}&amp;table={t_url}' class='btn-classic btn-xs'>Browse</a>
                            <a href='/table-editor?schema={schema_url}&amp;table={t_url}' class='btn-classic btn-xs'>Edit</a>
                            <button type='button' class='btn-classic btn-xs btn-tbl-truncate' data-table='{t_attr}'>Truncate</button>
                            <button type='button' class='btn-classic btn-xs btn-danger btn-tbl-drop' data-table='{t_attr}'>Drop</button>
                        </td>
                    </tr>"#,
            html_encode(&t.engine),
            fmt_num(t.rows),
            format_bytes(t.data_length),
            format_bytes(t.index_length),
            html_encode(&t.update_time),
        ));
    }

    if tables.is_empty() {
        sb.push_str("<tr><td colspan='7' class='empty-row'>No tables in this schema.</td></tr>");
    }

    sb.push_str(&format!(
        r#"
                </tbody>
            </table>
        </div>
        <div class='summary-footer'>
            <div class='summary-box'><span>Num. of Tables:</span> <strong>{}</strong></div>
            <div class='summary-spacer'></div>
            <div class='summary-box'><span>Rows:</span> <strong>{}</strong></div>
            <div class='summary-box'><span>Data Len:</span> <strong>{}</strong></div>
            <div class='summary-box'><span>Index Len:</span> <strong>{}</strong></div>
        </div>"#,
        fmt_num(tables.len() as u64),
        fmt_num(total_rows),
        format_bytes(total_data),
        format_bytes(total_idx),
    ));

    Ok(sb)
}

fn render_indices_tab(active: &ConnectionProfile, schema: &str) -> Result<String, String> {
    let indices = mysql_service::get_schema_indices(active, schema, None)?;
    let mut sb = String::from("<div class='grid-scroll-wrap'><table class='classic-grid'><thead><tr><th>Table</th><th>Index Name</th><th>Unique</th><th>Type</th><th>Columns</th></tr></thead><tbody>");
    for idx in &indices {
        sb.push_str(&format!(
            "<tr><td>{}</td><td><span class='ico-index'></span>{}</td><td>{}</td><td>{}</td><td><code>{}</code></td></tr>",
            html_encode(&idx.table_name),
            html_encode(&idx.index_name),
            if idx.non_unique { "No" } else { "Yes" },
            html_encode(&idx.index_type),
            html_encode(&idx.columns),
        ));
    }
    if indices.is_empty() {
        sb.push_str("<tr><td colspan='5' class='empty-row'>No indices found.</td></tr>");
    }
    sb.push_str("</tbody></table></div>");
    Ok(sb)
}

fn render_views_tab(active: &ConnectionProfile, schema: &str) -> Result<String, String> {
    let views = mysql_service::get_views(active, schema)?;
    let schema_url = url_encode(schema);
    let mut sb = String::from("<div class='grid-scroll-wrap'><table class='classic-grid'><thead><tr><th>View Name</th><th>Definer</th><th>Security</th><th>Updatable</th><th>Actions</th></tr></thead><tbody>");
    for v in &views {
        sb.push_str(&format!(
            "<tr><td>{}</td><td>{}</td><td>{}</td><td>{}</td><td><a href='/query?schema={schema_url}&amp;table={}' class='btn-classic btn-xs'>Select</a></td></tr>",
            html_encode(&v.view_name),
            html_encode(&v.definer),
            html_encode(&v.security_type),
            html_encode(&v.is_updatable),
            url_encode(&v.view_name),
        ));
    }
    if views.is_empty() {
        sb.push_str("<tr><td colspan='5' class='empty-row'>No views in this schema.</td></tr>");
    }
    sb.push_str("</tbody></table></div>");
    Ok(sb)
}

fn render_routines_tab(active: &ConnectionProfile, schema: &str) -> Result<String, String> {
    let routines = mysql_service::get_routines(active, schema)?;
    let mut sb = String::from("<div class='grid-scroll-wrap'><table class='classic-grid'><thead><tr><th>Routine Name</th><th>Type</th><th>Definer</th><th>Created</th><th>Last Altered</th></tr></thead><tbody>");
    for r in &routines {
        sb.push_str(&format!(
            "<tr><td>{}</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td></tr>",
            html_encode(&r.routine_name),
            html_encode(&r.routine_type),
            html_encode(&r.definer),
            html_encode(&r.created),
            html_encode(&r.modified),
        ));
    }
    if routines.is_empty() {
        sb.push_str("<tr><td colspan='5' class='empty-row'>No stored procedures or functions in this schema.</td></tr>");
    }
    sb.push_str("</tbody></table></div>");
    Ok(sb)
}
