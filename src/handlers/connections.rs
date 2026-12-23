use crate::config::{self, ConnectionProfile};
use crate::mysql_cli;
use crate::mysql_service;
use crate::web_util::{
    self, param, param_bool, param_int, param_or, static_script, write_error, write_html,
    write_success, PageTemplate,
};
use rusthttp::utility::{html_attribute_encode, html_encode};
use rusthttp::HttpContext;
use serde::Serialize;

#[derive(Serialize)]
#[serde(rename_all = "PascalCase")]
struct ClientProfile {
    id: String,
    name: String,
    host: String,
    port: u16,
    username: String,
    has_password: bool,
    default_database: String,
    ssl_mode: String,
    my_sql_bin_directory: String,
    command_timeout_seconds: u32,
    is_default: bool,
    is_active: bool,
}

pub fn handle_page(ctx: &mut HttpContext) {
    let pt = PageTemplate {
        title: "Server Connections - Database Navigator for MySQL".to_string(),
        body_class: "page-connections".to_string(),
        active_nav: "connections".to_string(),
        selected_schema: String::new(),
        extra_footer: static_script("/js/connections.js"),
    };

    let profiles = config::get_all();
    let active = config::get_active();
    let bin_dir = active
        .as_ref()
        .map(|p| p.my_sql_bin_directory.as_str())
        .unwrap_or("");
    let detected_mysql = mysql_cli::find_binary("mysql", bin_dir)
        .map(|p| p.display().to_string())
        .unwrap_or_else(|| "(not auto-detected)".to_string());
    let detected_dump = mysql_cli::find_binary("mysqldump", bin_dir)
        .map(|p| p.display().to_string())
        .unwrap_or_else(|| "(not auto-detected)".to_string());

    let client_list: Vec<ClientProfile> = profiles
        .iter()
        .map(|p| ClientProfile {
            id: p.id.clone(),
            name: p.name.clone(),
            host: p.host.clone(),
            port: p.port,
            username: p.username.clone(),
            has_password: !p.password.is_empty(),
            default_database: p.default_database.clone(),
            ssl_mode: p.ssl_mode.clone(),
            my_sql_bin_directory: p.my_sql_bin_directory.clone(),
            command_timeout_seconds: p.command_timeout_seconds,
            is_default: p.is_default,
            is_active: active
                .as_ref()
                .map(|a| a.id.eq_ignore_ascii_case(&p.id))
                .unwrap_or(false),
        })
        .collect();

    let client_json = serde_json::to_string(&client_list).unwrap_or_else(|_| "[]".to_string());
    let list_html = render_connection_list_html(&profiles, active.as_ref().map(|a| a.id.as_str()));

    let mut sb = pt.render_header();
    sb.push_str(&format!(
        r#"
<div class='workspace-tabs'>
    <div class='tab-strip'>
        <span class='tab-btn active'>Stored Connections</span>
    </div>
    <div class='tab-body'>
        <div class='section-header'>
            <div class='section-title'>Server Connection Configuration</div>
            <div class='section-subtitle'>Manage MySQL server profiles. Credentials are encrypted with your OS user vault key.</div>
        </div>

        <div class='dpapi-banner'>
            <div class='dpapi-title'>OS User Profile Encryption ({})</div>
            <div class='dpapi-meta'>
                <span><strong>Account:</strong> {}</span>
                <span><strong>Machine:</strong> {}</span>
                <span><strong>Encrypted Store:</strong> <code>{}</code></span>
            </div>
            <div class='dpapi-note'>This file can only be decrypted on this machine while signed into this user account.</div>
        </div>

        <div class='conn-grid'>
            <div class='conn-list-pane'>
                <div class='pane-toolbar'>
                    <span class='pane-title'>Saved Connections ({})</span>
                    <button type='button' id='btn-new-conn' class='btn-classic'>+ New Connection</button>
                </div>
                <div id='conn-list-container' class='conn-list'>
                    {}
                </div>
            </div>

            <div class='conn-form-pane'>
                <fieldset class='classic-fieldset'>
                    <legend id='form-legend'>Connection Settings</legend>
                    <input type='hidden' id='conn-id' value='' />

                    <div class='form-row'>
                        <label for='conn-name'>Connection Name:</label>
                        <input type='text' id='conn-name' placeholder='e.g. Local MySQL 8' />
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-host'>Server Host:</label>
                            <input type='text' id='conn-host' value='localhost' placeholder='localhost or IP' />
                        </div>
                        <div>
                            <label for='conn-port'>Port:</label>
                            <input type='number' id='conn-port' value='3306' min='1' max='65535' />
                        </div>
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-user'>Username:</label>
                            <input type='text' id='conn-user' value='root' />
                        </div>
                        <div>
                            <label for='conn-pass'>Password:</label>
                            <input type='password' id='conn-pass' placeholder='Enter password' autocomplete='off' />
                            <div id='pass-hint' class='field-hint' style='display:none;'>Leave blank to keep the currently encrypted password.</div>
                        </div>
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-db'>Default Schema (Optional):</label>
                            <input type='text' id='conn-db' placeholder='e.g. adriancs' />
                        </div>
                        <div>
                            <label for='conn-ssl'>SSL Mode:</label>
                            <select id='conn-ssl'>
                                <option value='Preferred'>Preferred</option>
                                <option value='None'>None</option>
                                <option value='Required'>Required</option>
                                <option value='VerifyCA'>VerifyCA</option>
                                <option value='VerifyFull'>VerifyFull</option>
                            </select>
                        </div>
                    </div>
                    <div class='form-row'>
                        <label for='conn-bindir'>MySQL Bin Directory (for Backup/Restore):</label>
                        <div class='input-with-btn'>
                            <input type='text' id='conn-bindir' placeholder='Optional: auto-detected from PATH and standard install folders' />
                            <button type='button' id='btn-browse-bindir' class='btn-classic'>Browse...</button>
                        </div>
                    </div>
                    <div class='form-row form-row-2'>
                        <div>
                            <label for='conn-timeout'>Command Timeout (sec):</label>
                            <input type='number' id='conn-timeout' value='60' min='5' max='3600' />
                        </div>
                        <div class='checkbox-wrap'>
                            <label class='check-label'>
                                <input type='checkbox' id='conn-default' />
                                Set as default connection on startup
                            </label>
                        </div>
                    </div>

                    <div id='conn-test-result' class='status-box' style='display:none;'></div>

                    <div class='form-actions'>
                        <button type='button' id='btn-test-conn' class='btn-classic'>Test Connection</button>
                        <button type='button' id='btn-save-conn' class='btn-classic btn-primary'>Save Encrypted</button>
                        <button type='button' id='btn-save-connect' class='btn-classic'>Save &amp; Connect</button>
                        <button type='button' id='btn-delete-conn' class='btn-classic btn-danger' style='display:none;'>Delete</button>
                    </div>
                </fieldset>

                <fieldset class='classic-fieldset mt-12'>
                    <legend>Detected MySQL CLI Tools</legend>
                    <div class='kv-line'><span>mysql:</span> <code>{}</code></div>
                    <div class='kv-line'><span>mysqldump:</span> <code>{}</code></div>
                </fieldset>
            </div>
        </div>
    </div>
</div>
<script>
const CONN_PROFILES = {};
</script>"#,
        html_encode(config::os_vault_label()),
        html_encode(&config::current_os_account()),
        html_encode(&config::current_machine_name()),
        html_encode(&config::storage_file_path().display().to_string()),
        profiles.len(),
        list_html,
        html_encode(&detected_mysql),
        html_encode(&detected_dump),
        client_json
    ));

    sb.push_str(&pt.render_footer());
    write_html(ctx, &sb);
}

pub fn handle_api(ctx: &mut HttpContext) {
    let action = param(ctx, "action").trim().to_ascii_lowercase();
    match action.as_str() {
        "save" => save_profile(ctx, false),
        "save-connect" => save_profile(ctx, true),
        "test" => test_profile(ctx),
        "connect" => {
            let id = param(ctx, "id");
            if config::set_active(id.trim()) {
                write_success(ctx, "Active connection switched.", serde_json::Value::Null);
            } else {
                write_error(ctx, "Connection profile not found.", 400);
            }
        }
        "delete" => {
            let id = param(ctx, "id");
            match config::delete(id.trim()) {
                Ok(true) => write_success(ctx, "Connection deleted.", serde_json::Value::Null),
                Ok(false) => write_error(ctx, "Connection profile not found.", 400),
                Err(e) => write_error(ctx, &e, 500),
            }
        }
        "browse-bindir" => {
            let initial = param(ctx, "initial");
            let mut dlg = rfd::FileDialog::new().set_title("Select MySQL bin directory");
            if !initial.trim().is_empty() {
                dlg = dlg.set_directory(initial.trim());
            }
            let picked = dlg
                .pick_folder()
                .map(|p| p.display().to_string())
                .unwrap_or_default();
            write_success(ctx, "OK", serde_json::json!({ "path": picked }));
        }
        "list-html" => {
            let all = config::get_all();
            let active = config::get_active();
            let html = render_connection_list_html(&all, active.as_ref().map(|a| a.id.as_str()));
            write_html(ctx, &html);
        }
        _ => write_error(ctx, &format!("Unknown action: {action}"), 400),
    }
}

fn save_profile(ctx: &mut HttpContext, connect_after: bool) {
    let id = param(ctx, "id").trim().to_string();
    let host = param(ctx, "host").trim().to_string();
    if host.is_empty() {
        write_error(ctx, "Server host is required.", 400);
        return;
    }
    let port = param_int(ctx, "port", 3306).clamp(1, 65535) as u16;
    let username = param(ctx, "username").trim().to_string();
    let mut name = param(ctx, "name").trim().to_string();
    if name.is_empty() {
        name = format!("{username}@{host}:{port}");
    }
    let profile = ConnectionProfile {
        id: id.clone(),
        name,
        host,
        port,
        username,
        password: param(ctx, "password"),
        default_database: param(ctx, "default_db").trim().to_string(),
        ssl_mode: param_or(ctx, "ssl_mode", "Preferred").trim().to_string(),
        my_sql_bin_directory: param(ctx, "bin_dir").trim().to_string(),
        command_timeout_seconds: param_int(ctx, "timeout", 60).max(5) as u32,
        is_default: param_bool(ctx, "is_default", false),
    };

    match config::save(profile, !id.is_empty()) {
        Ok(saved) => {
            if connect_after {
                config::set_active(&saved.id);
            }
            let msg = if connect_after {
                "Saved (encrypted) and connected."
            } else {
                "Connection saved and encrypted with OS user vault."
            };
            write_success(
                ctx,
                msg,
                serde_json::json!({ "Id": saved.id, "Name": saved.name }),
            );
        }
        Err(e) => write_error(ctx, &e, 500),
    }
}

fn test_profile(ctx: &mut HttpContext) {
    let id = param(ctx, "id").trim().to_string();
    let mut password = param(ctx, "password");
    if !id.is_empty() && password.is_empty() {
        if let Some(ex) = config::get_by_id(&id) {
            password = ex.password;
        }
    }
    let probe = ConnectionProfile {
        id: String::new(),
        name: String::new(),
        host: param_or(ctx, "host", "localhost").trim().to_string(),
        port: param_int(ctx, "port", 3306).clamp(1, 65535) as u16,
        username: param_or(ctx, "username", "root").trim().to_string(),
        password,
        default_database: param(ctx, "default_db").trim().to_string(),
        ssl_mode: param_or(ctx, "ssl_mode", "Preferred").trim().to_string(),
        my_sql_bin_directory: String::new(),
        command_timeout_seconds: 10,
        is_default: false,
    };

    let res = mysql_service::test_connection(&probe);
    if res.success {
        web_util::write_json(
            ctx,
            &serde_json::json!({ "success": true, "message": res.message, "data": res }),
            200,
        );
    } else {
        write_error(ctx, &res.message, 200);
    }
}

fn render_connection_list_html(profiles: &[ConnectionProfile], active_id: Option<&str>) -> String {
    if profiles.is_empty() {
        return "<div class='empty-box'>No saved connections yet.<br>Fill in the form on the right and click <strong>Save Encrypted</strong>.</div>".to_string();
    }

    let mut sb = String::new();
    for p in profiles {
        let is_active = active_id
            .map(|a| a.eq_ignore_ascii_case(&p.id))
            .unwrap_or(false);
        let id_attr = html_attribute_encode(&p.id);
        let db_badge = if p.default_database.trim().is_empty() {
            String::new()
        } else {
            format!(
                "<span class='badge badge-gray'>{}</span>",
                html_encode(&p.default_database)
            )
        };
        let def_badge = if p.is_default {
            "<span class='badge badge-blue'>Default</span>"
        } else {
            ""
        };
        let act_badge = if is_active {
            "<span class='badge badge-green'>Active</span>"
        } else {
            ""
        };
        let cls = if is_active { "conn-card active" } else { "conn-card" };
        sb.push_str(&format!(
            r#"
<div class='{cls}' data-id='{id_attr}'>
    <div class='conn-card-top'>
        <strong class='conn-card-name'>{}</strong>
        <div class='conn-badges'>{act_badge}{def_badge}{db_badge}</div>
    </div>
    <div class='conn-card-addr'>{}</div>
    <div class='conn-card-actions'>
        <button type='button' class='btn-classic btn-xs btn-conn-use' data-id='{id_attr}'>Connect</button>
        <button type='button' class='btn-classic btn-xs btn-conn-edit' data-id='{id_attr}'>Edit</button>
    </div>
</div>"#,
            html_encode(&p.name),
            html_encode(&p.display_address())
        ));
    }
    sb
}
