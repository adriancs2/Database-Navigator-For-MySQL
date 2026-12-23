use crate::config::{self, ConnectionProfile};
use crate::mysql_service::{self, QueryResult};
use crate::web_util::{fmt_num, param, write_html, PageTemplate};
use rusthttp::utility::{html_attribute_encode, html_encode};
use rusthttp::HttpContext;
use std::collections::BTreeMap;

pub fn handle_page(ctx: &mut HttpContext, section: &str) {
    let Some(active) = config::get_active() else {
        ctx.response.redirect("/connections");
        return;
    };

    let pt = PageTemplate {
        title: "Server Administration - Database Navigator for MySQL".to_string(),
        body_class: "page-server-info".to_string(),
        active_nav: section.to_string(),
        selected_schema: String::new(),
        extra_footer: String::new(),
    };

    let mut sb = pt.render_header();
    sb.push_str(&format!(
        r#"<div class='workspace-tabs'><div class='tab-strip'>
        <a href='/server-info' class='tab-btn {}'>Server Information</a>
        <a href='/variables' class='tab-btn {}'>Startup Variables</a>
        <a href='/users' class='tab-btn {}'>User Administration</a>
        <a href='/processlist' class='tab-btn {}'>Active Threads</a>
        <a href='/health' class='tab-btn {}'>Health &amp; Status</a>
    </div><div class='tab-body'>"#,
        if section == "server-info" { "active" } else { "" },
        if section == "variables" { "active" } else { "" },
        if section == "users" { "active" } else { "" },
        if section == "processlist" { "active" } else { "" },
        if section == "health" { "active" } else { "" },
    ));

    let filter = param(ctx, "q");
    match section {
        "variables" => match mysql_service::get_key_value_show(&active, "SHOW GLOBAL VARIABLES") {
            Ok(map) => render_kv_table(&mut sb, "MySQL Server Variables", &map, &filter),
            Err(e) => sb.push_str(&format!("<div class='status-box status-error'>{}</div>", html_encode(&e))),
        },
        "health" => match mysql_service::get_key_value_show(&active, "SHOW GLOBAL STATUS") {
            Ok(map) => render_kv_table(&mut sb, "MySQL Global Status", &map, &filter),
            Err(e) => sb.push_str(&format!("<div class='status-box status-error'>{}</div>", html_encode(&e))),
        },
        "processlist" => {
            let res = mysql_service::execute_query(&active, "", "SHOW FULL PROCESSLIST", 500);
            render_query_table(&mut sb, "Active Server Connections (SHOW FULL PROCESSLIST)", &res);
        }
        "users" => {
            let res = mysql_service::execute_query(
                &active,
                "",
                "SELECT User, Host, plugin, account_locked, password_expired FROM mysql.user ORDER BY User, Host",
                500,
            );
            render_query_table(&mut sb, "MySQL User Accounts", &res);
        }
        _ => render_server_summary(&mut sb, &active),
    }

    sb.push_str("</div></div>");
    sb.push_str(&pt.render_footer());
    write_html(ctx, &sb);
}

fn render_server_summary(sb: &mut String, active: &ConnectionProfile) {
    let vars = mysql_service::get_key_value_show(active, "SHOW GLOBAL VARIABLES").unwrap_or_default();
    let status = mysql_service::get_key_value_show(active, "SHOW GLOBAL STATUS").unwrap_or_default();

    let get = |m: &BTreeMap<String, String>, k: &str| -> String {
        m.get(k)
            .map(|v| html_encode(v))
            .unwrap_or_else(|| "-".to_string())
    };

    sb.push_str(&format!(
        r#"
<div class='section-header'>
    <div class='section-title'>Server Information</div>
    <div class='section-subtitle'>Connected to {}</div>
</div>
<div class='info-cards'>
    <fieldset class='classic-fieldset'>
        <legend>Server Details</legend>
        <div class='kv-line'><span>Version:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Version Comment:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Compile OS / Arch:</span> <strong>{} ({})</strong></div>
        <div class='kv-line'><span>Hostname:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Port:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Data Directory:</span> <code>{}</code></div>
        <div class='kv-line'><span>Default Charset:</span> <strong>{}</strong></div>
    </fieldset>
    <fieldset class='classic-fieldset'>
        <legend>Runtime Status</legend>
        <div class='kv-line'><span>Uptime (seconds):</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Threads Connected:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Threads Running:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>Total Questions:</span> <strong>{}</strong></div>
        <div class='kv-line'><span>InnoDB Buffer Pool:</span> <strong>{} bytes</strong></div>
        <div class='kv-line'><span>Max Connections:</span> <strong>{}</strong></div>
    </fieldset>
</div>"#,
        html_encode(&active.display_address()),
        get(&vars, "version"),
        get(&vars, "version_comment"),
        get(&vars, "version_compile_os"),
        get(&vars, "version_compile_machine"),
        get(&vars, "hostname"),
        get(&vars, "port"),
        get(&vars, "datadir"),
        get(&vars, "character_set_server"),
        get(&status, "Uptime"),
        get(&status, "Threads_connected"),
        get(&status, "Threads_running"),
        get(&status, "Questions"),
        get(&vars, "innodb_buffer_pool_size"),
        get(&vars, "max_connections"),
    ));
}

fn render_kv_table(sb: &mut String, title: &str, map: &BTreeMap<String, String>, filter: &str) {
    let f = filter.trim();
    let f_low = f.to_ascii_lowercase();
    sb.push_str(&format!(
        r#"
<div class='section-header-row'>
    <div>
        <div class='section-title'>{}</div>
        <div class='section-subtitle'>{} entries</div>
    </div>
    <form method='get' class='inline-filter'>
        <input type='text' name='q' value='{}' placeholder='Filter name...' />
        <button type='submit' class='btn-classic'>Filter</button>
    </form>
</div>
<div class='grid-scroll-wrap'>
<table class='classic-grid'>
    <thead><tr><th style='width:280px;'>Variable Name</th><th>Value</th></tr></thead>
    <tbody>"#,
        html_encode(title),
        fmt_num(map.len() as u64),
        html_attribute_encode(f),
    ));

    for (k, v) in map {
        if !f_low.is_empty() && !k.to_ascii_lowercase().contains(&f_low) {
            continue;
        }
        sb.push_str(&format!(
            "<tr><td><code>{}</code></td><td>{}</td></tr>",
            html_encode(k),
            html_encode(v)
        ));
    }
    sb.push_str("</tbody></table></div>");
}

fn render_query_table(sb: &mut String, title: &str, res: &QueryResult) {
    sb.push_str(&format!(
        "<div class='section-header'><div class='section-title'>{}</div></div>",
        html_encode(title)
    ));
    if !res.success {
        sb.push_str(&format!(
            "<div class='status-box status-error'>{}</div>",
            html_encode(&res.error_message)
        ));
        return;
    }

    sb.push_str("<div class='grid-scroll-wrap'><table class='classic-grid'><thead><tr>");
    for col in &res.columns {
        sb.push_str(&format!("<th>{}</th>", html_encode(col)));
    }
    sb.push_str("</tr></thead><tbody>");

    for (r_idx, row) in res.rows.iter().enumerate() {
        sb.push_str("<tr>");
        for (c_idx, val) in row.iter().enumerate() {
            if res.null_flags[r_idx][c_idx] {
                sb.push_str("<td><span class='null-badge'>NULL</span></td>");
            } else {
                sb.push_str(&format!("<td>{}</td>", html_encode(val)));
            }
        }
        sb.push_str("</tr>");
    }
    sb.push_str("</tbody></table></div>");
}
