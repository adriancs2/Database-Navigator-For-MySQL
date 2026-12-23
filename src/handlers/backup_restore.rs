use crate::config;
use crate::mysql_cli::{self, format_bytes};
use crate::mysql_service;
use crate::web_util::{
    fmt_num, param, param_bool, param_or, static_script, write_error, write_html, write_success,
    PageTemplate,
};
use chrono::Local;
use rusthttp::utility::{html_attribute_encode, html_encode};
use rusthttp::HttpContext;

pub fn handle_backup_page(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        ctx.response.redirect("/connections");
        return;
    };

    let pt = PageTemplate {
        title: "Backup - Database Navigator for MySQL".to_string(),
        body_class: "page-backup".to_string(),
        active_nav: "backup".to_string(),
        selected_schema: String::new(),
        extra_footer: static_script("/js/backup-restore.js"),
    };

    let schemas = mysql_service::get_databases(&active).unwrap_or_default();
    let has_dump = mysql_cli::find_binary("mysqldump", &active.my_sql_bin_directory).is_some();

    let mut sb = pt.render_header();
    sb.push_str(
        r#"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <button type='button' class='tab-btn active' data-tab='bk-tab-project'>Backup Project</button>
        <button type='button' class='tab-btn' data-tab='bk-tab-options'>Advanced Options</button>
    </div>
    <div class='tab-body'>
        <div class='section-header'>
            <div class='section-title'>Backup Project</div>
            <div class='section-subtitle'>Select a schema and tables to export using mysqldump</div>
        </div>"#,
    );

    if !has_dump {
        sb.push_str("<div class='status-box status-error'><strong>mysqldump not found.</strong> Please set your MySQL Bin Directory in <a href='/connections'>Server Connections</a>.</div>");
    }

    sb.push_str(
        r#"
        <div id='bk-tab-project' class='tab-pane active'>
            <fieldset class='classic-fieldset'>
                <legend>General</legend>
                <div class='form-row form-row-2'>
                    <div>
                        <label for='bk-schema'>Schema to Backup:</label>
                        <select id='bk-schema'>
                            <option value=''>-- Select Schema --</option>"#,
    );

    for s in &schemas {
        sb.push_str(&format!(
            "<option value='{}'>{}</option>",
            html_attribute_encode(s),
            html_encode(s)
        ));
    }

    sb.push_str(
        r#"
                        </select>
                    </div>
                    <div>
                        <label for='bk-output'>Output SQL File:</label>
                        <div class='input-with-btn'>
                            <input type='text' id='bk-output' placeholder='Choose destination .sql file...' />
                            <button type='button' id='btn-bk-browse' class='btn-classic'>Browse...</button>
                        </div>
                    </div>
                </div>
            </fieldset>

            <fieldset class='classic-fieldset mt-12'>
                <legend>Backup Content (leave all checked for full schema dump)</legend>
                <div class='pane-toolbar'>
                    <button type='button' id='btn-bk-sel-all' class='btn-classic btn-xs'>Select All</button>
                    <button type='button' id='btn-bk-sel-none' class='btn-classic btn-xs'>Select None</button>
                    <span id='bk-table-count' class='hint-muted'>Select a schema to load tables.</span>
                </div>
                <div id='bk-tables-list' class='bk-tables-box'>
                    <div class='empty-hint'>No schema selected.</div>
                </div>
            </fieldset>
        </div>

        <div id='bk-tab-options' class='tab-pane'>
            <fieldset class='classic-fieldset'>
                <legend>mysqldump Options</legend>
                <div class='check-grid'>
                    <label class='check-label'><input type='checkbox' id='bk-single-tx' checked /> Single transaction (--single-transaction, recommended for InnoDB)</label>
                    <label class='check-label'><input type='checkbox' id='bk-drop' checked /> Add DROP TABLE IF EXISTS (--add-drop-table)</label>
                    <label class='check-label'><input type='checkbox' id='bk-routines' checked /> Include stored procedures &amp; functions (--routines)</label>
                    <label class='check-label'><input type='checkbox' id='bk-triggers' checked /> Include triggers (--triggers)</label>
                    <label class='check-label'><input type='checkbox' id='bk-nodata' /> Structure only (--no-data)</label>
                    <label class='check-label'><input type='checkbox' id='bk-nocreate' /> Data only (--no-create-info)</label>
                </div>
            </fieldset>
        </div>

        <div id='bk-status' class='status-box mt-12' style='display:none;'></div>

        <div class='bottom-action-bar'>
            <button type='button' id='btn-bk-execute' class='btn-classic btn-primary'>Execute Backup Now</button>
        </div>
    </div>
</div>"#,
    );

    sb.push_str(&pt.render_footer());
    write_html(ctx, &sb);
}

pub fn handle_backup_api(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        write_error(ctx, "No active MySQL connection.", 400);
        return;
    };

    let action = param(ctx, "action").trim().to_ascii_lowercase();
    match action.as_str() {
        "load-tables" => {
            let schema = param(ctx, "schema").trim().to_string();
            if schema.is_empty() {
                write_html(ctx, "<div class='empty-hint'>No schema selected.</div>");
                return;
            }
            match mysql_service::get_tables_with_stats(&active, &schema) {
                Ok(tables) if tables.is_empty() => {
                    write_html(ctx, "<div class='empty-hint'>No tables in this schema.</div>");
                }
                Ok(tables) => {
                    let mut sb = String::from("<table class='classic-grid'><thead><tr><th style='width:28px;'></th><th>Table</th><th class='num' style='width:80px;'>Rows</th><th style='width:100px;'>Data</th></tr></thead><tbody>");
                    for t in &tables {
                        sb.push_str(&format!(
                            "<tr><td class='center'><input type='checkbox' class='bk-tbl-chk' value='{}' checked /></td><td><span class='ico-table'></span>{}</td><td class='num'>{}</td><td>{}</td></tr>",
                            html_attribute_encode(&t.table_name),
                            html_encode(&t.table_name),
                            fmt_num(t.rows),
                            format_bytes(t.data_length),
                        ));
                    }
                    sb.push_str("</tbody></table>");
                    write_html(ctx, &sb);
                }
                Err(e) => write_html(ctx, &format!("<div class='status-box status-error'>{}</div>", html_encode(&e))),
            }
        }
        "browse-output" => {
            let schema = param(ctx, "schema").trim().to_string();
            let stamp = Local::now().format("%Y%m%d_%H%M");
            let def_name = if schema.is_empty() {
                format!("backup_{stamp}.sql")
            } else {
                format!("{schema}_{stamp}.sql")
            };
            let path = rfd::FileDialog::new()
                .set_title("Save MySQL Backup As")
                .add_filter("SQL Files", &["sql"])
                .set_file_name(&def_name)
                .save_file()
                .map(|p| p.display().to_string())
                .unwrap_or_default();
            write_success(ctx, "OK", serde_json::json!({ "path": path }));
        }
        "execute" => {
            let schema = param(ctx, "schema").trim().to_string();
            let output_file = param(ctx, "output_file").trim().to_string();
            let all_tables = param_bool(ctx, "all_tables", true);
            let tables_csv = param(ctx, "tables");

            if schema.is_empty() {
                write_error(ctx, "Please select a schema.", 400);
                return;
            }
            if output_file.is_empty() {
                write_error(ctx, "Please choose an output .sql file.", 400);
                return;
            }

            let selected: Vec<String> = if !all_tables && !tables_csv.trim().is_empty() {
                tables_csv
                    .split(',')
                    .map(|s| s.trim().to_string())
                    .filter(|s| !s.is_empty())
                    .collect()
            } else {
                Vec::new()
            };

            let res = mysql_cli::run_backup(
                &active,
                &schema,
                &selected,
                &output_file,
                param_bool(ctx, "single_tx", true),
                param_bool(ctx, "add_drop", true),
                param_bool(ctx, "no_data", false),
                param_bool(ctx, "no_create", false),
                param_bool(ctx, "routines", true),
                param_bool(ctx, "triggers", true),
            );
            if res.success {
                write_success(ctx, &res.summary, serde_json::Value::Null);
            } else {
                write_error(ctx, &res.summary, 200);
            }
        }
        _ => write_error(ctx, &format!("Unknown action: {action}"), 400),
    }
}

pub fn handle_restore_page(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        ctx.response.redirect("/connections");
        return;
    };

    let pt = PageTemplate {
        title: "Restore - Database Navigator for MySQL".to_string(),
        body_class: "page-restore".to_string(),
        active_nav: "restore".to_string(),
        selected_schema: String::new(),
        extra_footer: static_script("/js/backup-restore.js"),
    };

    let schemas = mysql_service::get_databases(&active).unwrap_or_default();
    let has_mysql = mysql_cli::find_binary("mysql", &active.my_sql_bin_directory).is_some();

    let mut sb = pt.render_header();
    sb.push_str(
        r#"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <span class='tab-btn active'>General</span>
    </div>
    <div class='tab-body'>
        <div class='section-header'>
            <div class='section-title'>Restore Options</div>
            <div class='section-subtitle'>Please select how the backup should be restored.</div>
        </div>"#,
    );

    if !has_mysql {
        sb.push_str("<div class='status-box status-error'><strong>mysql client not found.</strong> Please set your MySQL Bin Directory in <a href='/connections'>Server Connections</a>.</div>");
    }

    sb.push_str(
        r#"
        <fieldset class='classic-fieldset'>
            <legend>General</legend>
            <div class='form-row'>
                <label for='rs-file'>File to restore:</label>
                <div class='input-with-btn'>
                    <input type='text' id='rs-file' placeholder='Select a .sql backup file...' />
                    <button type='button' id='btn-rs-browse' class='btn-classic'>Open Backup File</button>
                </div>
            </div>

            <div class='form-row'>
                <label>Target Schema:</label>
                <div class='radio-stack'>
                    <label class='check-label'>
                        <input type='radio' name='rs-target-mode' value='original' />
                        Original schema (uses CREATE DATABASE / USE statements inside the SQL file)
                    </label>
                    <label class='check-label'>
                        <input type='radio' name='rs-target-mode' value='another' checked />
                        Another schema:
                        <select id='rs-schema-select' style='width:240px; margin-left:8px;'>
                            <option value=''>-- Select Schema --</option>"#,
    );

    for s in &schemas {
        sb.push_str(&format!(
            "<option value='{}'>{}</option>",
            html_attribute_encode(s),
            html_encode(s)
        ));
    }

    sb.push_str(
        r#"
                        </select>
                        <input type='text' id='rs-schema-custom' placeholder='or type new schema name' style='width:180px; margin-left:6px;' />
                    </label>
                </div>
            </div>
        </fieldset>

        <fieldset class='classic-fieldset mt-12'>
            <legend>Options</legend>
            <div class='check-grid'>
                <label class='check-label'><input type='checkbox' id='rs-ignore-errors' /> Ignore Errors (--force)</label>
                <label class='check-label'><input type='checkbox' id='rs-create-db' checked /> Create database(s) if they don't exist</label>
            </div>
        </fieldset>

        <fieldset class='classic-fieldset mt-12'>
            <legend>Character Set</legend>
            <div class='form-row form-row-2'>
                <div>
                    <label for='rs-charset'>File Charset:</label>
                    <select id='rs-charset'>
                        <option value='utf8mb4' selected>utf8mb4</option>
                        <option value='utf8'>utf8</option>
                        <option value='latin1'>latin1</option>
                    </select>
                </div>
                <div class='field-hint' style='align-self:center;'>
                    UTF-8 BOM and UTF-16 SQL files are automatically detected and streamed as clean UTF-8 to mysql.
                </div>
            </div>
        </fieldset>

        <div id='rs-status' class='status-box mt-12' style='display:none;'></div>

        <div class='bottom-action-bar'>
            <button type='button' id='btn-rs-browse-bottom' class='btn-classic'>Open Backup File</button>
            <button type='button' id='btn-rs-start' class='btn-classic btn-primary'>Start Restore</button>
        </div>
    </div>
</div>"#,
    );

    sb.push_str(&pt.render_footer());
    write_html(ctx, &sb);
}

pub fn handle_restore_api(ctx: &mut HttpContext) {
    let Some(active) = config::get_active() else {
        write_error(ctx, "No active MySQL connection.", 400);
        return;
    };

    let action = param(ctx, "action").trim().to_ascii_lowercase();
    match action.as_str() {
        "browse-file" => {
            let path = rfd::FileDialog::new()
                .set_title("Open MySQL Backup File")
                .add_filter("SQL Files", &["sql"])
                .pick_file()
                .map(|p| p.display().to_string())
                .unwrap_or_default();
            write_success(ctx, "OK", serde_json::json!({ "path": path }));
        }
        "start" => {
            let input_file = param(ctx, "input_file").trim().to_string();
            let use_original = param(ctx, "target_mode").eq_ignore_ascii_case("original");
            let target_schema = param(ctx, "target_schema").trim().to_string();
            let ignore_errors = param_bool(ctx, "ignore_errors", false);
            let create_db = param_bool(ctx, "create_db", true);
            let charset = param_or(ctx, "charset", "utf8mb4");

            if input_file.is_empty() {
                write_error(ctx, "Please select a .sql file to restore.", 400);
                return;
            }
            if !use_original && target_schema.is_empty() {
                write_error(ctx, "Please select or enter a target schema.", 400);
                return;
            }

            let res = mysql_cli::run_restore(
                &active,
                &input_file,
                &target_schema,
                use_original,
                create_db,
                ignore_errors,
                &charset,
            );
            if res.success {
                write_success(ctx, &res.summary, serde_json::Value::Null);
            } else {
                write_error(ctx, &res.summary, 200);
            }
        }
        _ => write_error(ctx, &format!("Unknown action: {action}"), 400),
    }
}
