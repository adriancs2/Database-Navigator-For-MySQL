use crate::config;
use crate::mysql_service::{self, escape_identifier, QueryResult};
use crate::web_util::{
    fmt_num, param, param_bool, param_int, static_script, write_error, write_html, write_json,
    write_success, PageTemplate,
};
use rusthttp::utility::{html_attribute_encode, html_encode};
use rusthttp::HttpContext;
use std::collections::BTreeMap;

pub fn handle_page(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        ctx.response.redirect("/connections");
        return;
    };

    let mut schema = param(ctx, "schema").trim().to_string();
    let table = param(ctx, "table").trim().to_string();

    if schema.is_empty() {
        schema = active.default_database.clone();
    }

    let initial_sql = if !schema.is_empty() && !table.is_empty() {
        format!(
            "SELECT * FROM `{}`.`{}` LIMIT 500",
            escape_identifier(&schema),
            escape_identifier(&table)
        )
    } else {
        String::new()
    };

    let pt = PageTemplate {
        title: "Query Browser - Database Navigator for MySQL".to_string(),
        body_class: "page-query".to_string(),
        active_nav: "query".to_string(),
        selected_schema: schema.clone(),
        extra_footer: static_script("/js/query-browser.js"),
    };

    let tables = if !schema.is_empty() {
        mysql_service::get_tables_with_stats(&active, &schema).unwrap_or_default()
    } else {
        Vec::new()
    };

    let mut sb = pt.render_header();
    sb.push_str(&format!(
        r#"
<div class='qb-toolbar'>
    <button type='button' id='btn-qb-exec' class='btn-classic btn-primary' title='Execute Query (Ctrl+Enter)'>&#9654; Execute</button>
    <button type='button' id='btn-qb-explain' class='btn-classic' title='EXPLAIN current query'>Explain</button>
    <button type='button' id='btn-qb-clear' class='btn-classic'>Clear</button>
    <span class='toolbar-sep'></span>
    <label class='toolbar-label'>Schema:
        <input type='text' id='qb-schema' value='{}' style='width:140px;' placeholder='(default)' />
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
            <textarea id='qb-sql' class='sql-textarea qb-sql-area' spellcheck='false' placeholder='SELECT * FROM ...'>{}</textarea>
        </div>
        <div class='qb-result-box'>
            <div id='qb-result-container' class='qb-result-scroll'>
                <div class='empty-box'>Run a SQL query to see results here.</div>
            </div>
            <div id='qb-status-bar' class='qb-status-bar'>Ready.</div>
        </div>
    </div>

    <div class='qb-right-pane'>
        <div class='panel-caption'>Tables in {}</div>
        <div class='qb-table-list'>"#,
        html_attribute_encode(&schema),
        html_encode(&initial_sql),
        html_encode(if schema.is_empty() { "(none)" } else { &schema }),
    ));

    for t in &tables {
        let t_enc = html_encode(&t.table_name);
        let t_attr = html_attribute_encode(&t.table_name);
        sb.push_str(&format!(
            "<div class='qb-tbl-item' data-table='{t_attr}' title='Double-click to SELECT * FROM {t_attr}'><span class='ico-table'></span><span>{t_enc}</span></div>"
        ));
    }
    if tables.is_empty() {
        sb.push_str("<div class='empty-hint'>Select a schema on the left to list its tables.</div>");
    }

    sb.push_str(&format!(
        r#"
        </div>
        <div class='panel-caption mt-8'>Query History</div>
        <div id='qb-history-list' class='qb-history-list'>
            <div class='empty-hint'>No queries run yet.</div>
        </div>
    </div>
</div>
<script>
const QB_AUTO_RUN = {};
</script>"#,
        if !initial_sql.is_empty() { "true" } else { "false" }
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
    let max_rows = param_int(ctx, "limit", 500).clamp(1, 10000) as usize;

    match action.as_str() {
        "execute" | "explain" => {
            if sql.is_empty() {
                write_error(ctx, "SQL query is empty.", 400);
                return;
            }
            let final_sql = if action == "explain" {
                format!("EXPLAIN {sql}")
            } else {
                sql
            };
            let res = mysql_service::execute_query(&active, &schema, &final_sql, max_rows);
            if !res.success {
                write_json(
                    ctx,
                    &serde_json::json!({
                        "success": false,
                        "message": res.error_message,
                        "elapsed_ms": (res.elapsed_ms * 10.0).round() / 10.0,
                        "html": format!("<div class='status-box status-error'>{}</div>", html_encode(&res.error_message))
                    }),
                    200,
                );
                return;
            }

            let html = render_result_html(&res);
            let edit_hint = if res.is_editable {
                " | Double-click cell to edit, right-click for copy options"
            } else {
                " | Right-click cell for copy options"
            };
            let status_msg = if res.has_result_set {
                let trunc = if res.truncated {
                    format!(" (truncated at {})", fmt_num(max_rows as u64))
                } else {
                    String::new()
                };
                format!(
                    "{} row(s) fetched in {:.4}s{}{}",
                    fmt_num(res.rows.len() as u64),
                    res.elapsed_ms / 1000.0,
                    trunc,
                    edit_hint
                )
            } else {
                format!(
                    "Query OK, {} row(s) affected ({:.4}s)",
                    fmt_num(res.affected_rows),
                    res.elapsed_ms / 1000.0
                )
            };

            write_json(
                ctx,
                &serde_json::json!({
                    "success": true,
                    "message": status_msg,
                    "elapsed_ms": (res.elapsed_ms * 10.0).round() / 10.0,
                    "html": html
                }),
                200,
            );
        }
        "update-cell" => {
            let table = param(ctx, "table").trim().to_string();
            let column = param(ctx, "column").trim().to_string();
            let value = param(ctx, "value");
            let is_null = param_bool(ctx, "is_null", false);
            let pk_json = param(ctx, "pk_json").trim().to_string();

            let pk_values: BTreeMap<String, String> =
                serde_json::from_str(&pk_json).unwrap_or_default();

            match mysql_service::update_single_cell(
                &active, &schema, &table, &column, &value, is_null, &pk_values,
            ) {
                Ok(aff) => write_success(
                    ctx,
                    &format!("Updated `{column}` ({aff} row affected)."),
                    serde_json::Value::Null,
                ),
                Err(e) => write_error(ctx, &e, 200),
            }
        }
        _ => write_error(ctx, &format!("Unknown action: {action}"), 400),
    }
}

fn render_result_html(res: &QueryResult) -> String {
    if !res.has_result_set {
        return format!(
            "<div class='status-box status-ok'>Query executed successfully. Affected rows: <strong>{}</strong> ({:.1} ms)</div>",
            fmt_num(res.affected_rows),
            res.elapsed_ms
        );
    }

    let editable = if res.is_editable { "1" } else { "0" };
    let pk_cols = res.primary_key_columns.join(",");

    let mut sb = format!(
        "<table class='classic-grid qb-result-grid' data-editable='{editable}' data-schema='{}' data-table='{}' data-pk-cols='{}'><thead><tr><th class='row-num-col'>#</th>",
        html_attribute_encode(&res.edit_schema),
        html_attribute_encode(&res.edit_table),
        html_attribute_encode(&pk_cols),
    );
    for col in &res.columns {
        sb.push_str(&format!(
            "<th data-col='{}'>{}</th>",
            html_attribute_encode(col),
            html_encode(col)
        ));
    }
    sb.push_str("</tr></thead><tbody>");

    for (r_idx, row) in res.rows.iter().enumerate() {
        sb.push_str(&format!("<tr><td class='row-num-col'>{}</td>", r_idx + 1));
        let nulls = &res.null_flags[r_idx];
        let blobs = &res.blob_flags[r_idx];

        for (c_idx, val) in row.iter().enumerate() {
            let col_attr = html_attribute_encode(&res.columns[c_idx]);
            if nulls[c_idx] {
                sb.push_str(&format!(
                    "<td class='qb-cell' data-col='{col_attr}' data-val='' data-null='1' data-blob='0'><span class='null-badge'>NULL</span></td>"
                ));
            } else if blobs[c_idx] {
                let val_attr = html_attribute_encode(val);
                sb.push_str(&format!(
                    "<td class='qb-cell' data-col='{col_attr}' data-val='{val_attr}' data-null='0' data-blob='1'><span class='blob-badge'>{}</span></td>",
                    html_encode(val)
                ));
            } else {
                let val_attr = html_attribute_encode(val);
                let char_count = val.chars().count();
                let (display, title_attr) = if char_count > 240 {
                    let short: String = val.chars().take(240).collect();
                    let tip: String = val.chars().take(1000).collect();
                    (
                        format!("{short}..."),
                        format!(" title='{}'", html_attribute_encode(&tip)),
                    )
                } else {
                    (val.clone(), String::new())
                };
                sb.push_str(&format!(
                    "<td class='qb-cell' data-col='{col_attr}' data-val='{val_attr}' data-null='0' data-blob='0'{title_attr}>{}</td>",
                    html_encode(&display)
                ));
            }
        }
        sb.push_str("</tr>");
    }

    if res.rows.is_empty() {
        sb.push_str(&format!(
            "<tr><td colspan='{}' class='empty-row'>(0 rows returned)</td></tr>",
            res.columns.len() + 1
        ));
    }

    sb.push_str("</tbody></table>");
    sb
}
