use crate::config;
use crate::mysql_service;
use rusthttp::utility::{html_attribute_encode, html_encode, url_encode};
use rusthttp::HttpContext;
use serde::Serialize;
use std::path::{Path, PathBuf};
use std::time::UNIX_EPOCH;

pub fn web_root() -> PathBuf {
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            let cand = dir.join("wwwroot");
            if cand.is_dir() {
                return cand;
            }
        }
    }
    let cwd = std::env::current_dir().unwrap_or_else(|_| PathBuf::from("."));
    let cand = cwd.join("wwwroot");
    if cand.is_dir() {
        return cand;
    }
    PathBuf::from("wwwroot")
}

pub fn static_css(path: &str) -> String {
    format!("<link rel='stylesheet' href='{}?v={}' />", path, asset_version(path))
}

pub fn static_script(path: &str) -> String {
    format!("<script src='{}?v={}'></script>", path, asset_version(path))
}

fn asset_version(path: &str) -> u64 {
    let rel = path.trim_start_matches('/');
    let full = web_root().join(rel);
    std::fs::metadata(full)
        .and_then(|m| m.modified())
        .ok()
        .and_then(|t| t.duration_since(UNIX_EPOCH).ok())
        .map(|d| d.as_secs())
        .unwrap_or(0)
}

pub fn try_serve_static(ctx: &mut HttpContext) -> bool {
    let p = ctx.request.path().to_ascii_lowercase();
    if !p.starts_with("/css/") && !p.starts_with("/js/") {
        return false;
    }
    let rel = p.trim_start_matches('/');
    if rel.contains("..") {
        ctx.response.status_code = 403;
        return true;
    }
    let full = web_root().join(rel);
    if !full.is_file() {
        ctx.response.status_code = 404;
        return true;
    }

    let ct = match Path::new(&full)
        .extension()
        .and_then(|e| e.to_str())
        .unwrap_or("")
    {
        "css" => "text/css; charset=utf-8",
        "js" => "application/javascript; charset=utf-8",
        "svg" => "image/svg+xml",
        "png" => "image/png",
        _ => "application/octet-stream",
    };
    ctx.response.content_type = ct.to_string();
    ctx.response.set_header("Cache-Control", "no-cache");
    let _ = ctx.response.transmit_file(&full);
    true
}

pub fn param(ctx: &mut HttpContext, key: &str) -> String {
    let form_val = ctx.request.form().get(key).map(|s| s.to_string());
    if let Some(v) = form_val {
        return v;
    }
    ctx.request
        .query_string()
        .get(key)
        .map(|s| s.to_string())
        .unwrap_or_default()
}

pub fn param_or(ctx: &mut HttpContext, key: &str, fallback: &str) -> String {
    let v = param(ctx, key);
    if v.is_empty() { fallback.to_string() } else { v }
}

pub fn param_int(ctx: &mut HttpContext, key: &str, fallback: i64) -> i64 {
    param(ctx, key).trim().parse::<i64>().unwrap_or(fallback)
}

pub fn param_bool(ctx: &mut HttpContext, key: &str, fallback: bool) -> bool {
    match param(ctx, key).trim().to_ascii_lowercase().as_str() {
        "1" | "true" | "yes" | "on" => true,
        "0" | "false" | "no" | "off" => false,
        _ => fallback,
    }
}

pub fn write_html(ctx: &mut HttpContext, html: &str) {
    ctx.response.status_code = 200;
    ctx.response.content_type = "text/html; charset=utf-8".to_string();
    ctx.response.set_header("Cache-Control", "no-store");
    ctx.response.write(html);
}

pub fn write_json<T: Serialize>(ctx: &mut HttpContext, val: &T, status: u16) {
    ctx.response.status_code = status;
    ctx.response.content_type = "application/json; charset=utf-8".to_string();
    ctx.response.set_header("Cache-Control", "no-store");
    let s = serde_json::to_string(val).unwrap_or_else(|_| "{}".to_string());
    ctx.response.write(s);
}

pub fn write_success(ctx: &mut HttpContext, message: &str, data: serde_json::Value) {
    write_json(
        ctx,
        &serde_json::json!({ "success": true, "message": message, "data": data }),
        200,
    );
}

pub fn write_error(ctx: &mut HttpContext, message: &str, status: u16) {
    write_json(
        ctx,
        &serde_json::json!({ "success": false, "message": message }),
        status,
    );
}

pub fn fmt_num(n: u64) -> String {
    let s = n.to_string();
    let mut out = String::with_capacity(s.len() + s.len() / 3);
    for (i, ch) in s.chars().rev().enumerate() {
        if i > 0 && i % 3 == 0 {
            out.push(',');
        }
        out.push(ch);
    }
    out.chars().rev().collect()
}

pub struct PageTemplate {
    pub title: String,
    pub body_class: String,
    pub active_nav: String,
    pub selected_schema: String,
    pub extra_footer: String,
}

impl PageTemplate {
    pub fn render_header(&self) -> String {
        let active = config::get_active();
        let all_profiles = config::get_all();

        let (schemas, schema_err) = if let Some(ref p) = active {
            match mysql_service::get_databases(p) {
                Ok(list) => (list, None),
                Err(e) => (Vec::new(), Some(e)),
            }
        } else {
            (Vec::new(), None)
        };

        let mut sb = String::with_capacity(4096);
        sb.push_str(&format!(
            r#"<!DOCTYPE html>
<html lang='en'>
<head>
    <meta charset='utf-8' />
    <meta name='viewport' content='width=device-width, initial-scale=1' />
    <title>{}</title>
    {}
</head>
<body class='{}'>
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
            <span class='conn-label'>Connection:</span>
            <select id='global-conn-select' class='conn-select' aria-label='Active MySQL Connection'>"#,
            html_encode(&self.title),
            static_css("/css/site.css"),
            html_attribute_encode(&self.body_class)
        ));

        if all_profiles.is_empty() {
            sb.push_str("<option value=''>-- No Saved Connections --</option>");
        } else {
            for p in &all_profiles {
                let sel = if active
                    .as_ref()
                    .map(|a| a.id.eq_ignore_ascii_case(&p.id))
                    .unwrap_or(false)
                {
                    " selected"
                } else {
                    ""
                };
                sb.push_str(&format!(
                    "<option value='{}'{}>{}</option>",
                    html_attribute_encode(&p.id),
                    sel,
                    html_encode(&format!("{} ({})", p.name, p.display_address()))
                ));
            }
        }

        sb.push_str(&format!(
            r#"</select>
            <a href='/connections' class='btn-classic btn-sm'>Manage...</a>
        </div>
    </header>
    <div class='app-body'>
        <aside class='left-sidebar'>
            <nav class='nav-panel' aria-label='Main Navigation'>
                {}
                {}
                {}
                {}
                {}
                {}
                {}
                {}
                {}
                {}
            </nav>
            <div class='schemata-panel'>
                <div class='panel-caption'>Schemata</div>
                <div class='search-box'>
                    <input type='text' id='sidebar-schema-filter' placeholder='Filter schemata...' autocomplete='off' />
                </div>
                <div class='schemata-list' id='sidebar-schemata-list'>"#,
            self.nav_item("connections", "/connections", "Server Connections", ICON_KEY),
            self.nav_item("server-info", "/server-info", "Server Information", ICON_SERVER),
            self.nav_item("variables", "/variables", "Startup Variables", ICON_GEAR),
            self.nav_item("users", "/users", "User Administration", ICON_USERS),
            self.nav_item("processlist", "/processlist", "Active Threads", ICON_ACTIVITY),
            self.nav_item("health", "/health", "Health & Status", ICON_PULSE),
            self.nav_item("backup", "/backup", "Backup", ICON_BACKUP),
            self.nav_item("restore", "/restore", "Restore", ICON_RESTORE),
            self.nav_item("catalogs", "/catalogs", "Catalogs", ICON_CATALOGS),
            self.nav_item("query", "/query", "Query Browser", ICON_QUERY),
        ));

        if active.is_none() {
            sb.push_str("<div class='empty-hint'>No connection selected.<br><a href='/connections'>Configure a server</a></div>");
        } else if let Some(err) = schema_err {
            sb.push_str(&format!(
                "<div class='empty-hint error-text'>{}</div>",
                html_encode(&err)
            ));
        } else {
            let base = if self.active_nav == "query" {
                "/query?schema="
            } else {
                "/catalogs?schema="
            };
            for s in &schemas {
                let cls = if s.eq_ignore_ascii_case(&self.selected_schema) {
                    "schema-item active"
                } else {
                    "schema-item"
                };
                sb.push_str(&format!(
                    "<a href='{base}{}' class='{cls}' data-schema='{}'><span class='ico-db'></span><span class='schema-name'>{}</span></a>",
                    url_encode(s),
                    html_attribute_encode(&s.to_ascii_lowercase()),
                    html_encode(s)
                ));
            }
        }

        sb.push_str(
            r#"</div>
            </div>
        </aside>
        <main class='main-workspace'>
            <div id='toast-container' class='toast-container'></div>"#,
        );
        sb
    }

    pub fn render_footer(&self) -> String {
        format!(
            r#"
        </main>
    </div>
</div>
{}
{}
</body>
</html>"#,
            static_script("/js/site.js"),
            self.extra_footer
        )
    }

    fn nav_item(&self, key: &str, href: &str, label: &str, svg: &str) -> String {
        let cls = if self.active_nav.eq_ignore_ascii_case(key) {
            "nav-item active"
        } else {
            "nav-item"
        };
        format!(
            "<a href='{href}' class='{cls}'><span class='nav-ico'>{svg}</span><span>{}</span></a>",
            html_encode(label)
        )
    }
}

const ICON_KEY: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><path fill='#c98a12' d='M10.5 2a3.5 3.5 0 0 0-3.3 4.6L2 11.8V14h2.2l1-1h1.3v-1.5H8l1.2-1.2A3.5 3.5 0 1 0 10.5 2zm0 2a1.5 1.5 0 1 1 0 3 1.5 1.5 0 0 1 0-3z'/></svg>";
const ICON_SERVER: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><rect x='2' y='2' width='12' height='5' rx='1' fill='#6b8fb8' stroke='#3d5a7a'/><rect x='2' y='9' width='12' height='5' rx='1' fill='#6b8fb8' stroke='#3d5a7a'/><circle cx='4.5' cy='4.5' r='1' fill='#aef0a5'/><circle cx='4.5' cy='11.5' r='1' fill='#aef0a5'/></svg>";
const ICON_GEAR: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><circle cx='8' cy='8' r='5' fill='none' stroke='#5b7a99' stroke-width='2'/><circle cx='8' cy='8' r='2' fill='#5b7a99'/></svg>";
const ICON_USERS: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><circle cx='6' cy='5' r='2.5' fill='#4a7db5'/><path fill='#4a7db5' d='M1.5 13c0-2.5 2-4 4.5-4s4.5 1.5 4.5 4z'/><circle cx='11.5' cy='6' r='2' fill='#7fa3cc'/><path fill='#7fa3cc' d='M10 13c0-1.8 1.2-3 3-3 1 0 1.8.6 2 1.5V13z'/></svg>";
const ICON_ACTIVITY: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><rect x='1.5' y='3' width='13' height='9' rx='1' fill='#4b79ad' stroke='#2f527a'/><rect x='3' y='4.5' width='10' height='6' fill='#d7ebff'/><rect x='5.5' y='12.5' width='5' height='1.5' fill='#4b79ad'/></svg>";
const ICON_PULSE: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><rect x='1.5' y='2.5' width='13' height='11' rx='1' fill='#1e3d59'/><polyline points='2.5,8.5 5.5,8.5 7,4.5 9,11.5 10.5,8.5 13.5,8.5' fill='none' stroke='#54e38e' stroke-width='1.5'/></svg>";
const ICON_BACKUP: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><ellipse cx='8' cy='4' rx='5.5' ry='2' fill='#8ca7c4' stroke='#496480'/><path d='M2.5 4v7c0 1.1 2.5 2 5.5 2s5.5-.9 5.5-2V4' fill='#b4c8de' stroke='#496480'/><path d='M10 7l3-3v2h2v2h-2v2z' fill='#d64545'/></svg>";
const ICON_RESTORE: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><ellipse cx='8' cy='4' rx='5.5' ry='2' fill='#8ca7c4' stroke='#496480'/><path d='M2.5 4v7c0 1.1 2.5 2 5.5 2s5.5-.9 5.5-2V4' fill='#b4c8de' stroke='#496480'/><path d='M13 6l-3 3V7H8V5h2V3z' fill='#2f9e44'/></svg>";
const ICON_CATALOGS: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><ellipse cx='6' cy='4' rx='4.5' ry='1.7' fill='#f5d36c' stroke='#a88016'/><path d='M1.5 4v7.5c0 1 2 1.7 4.5 1.7s4.5-.7 4.5-1.7V4' fill='#fae08c' stroke='#a88016'/><rect x='7.5' y='7.5' width='7' height='6.5' fill='#e8f2fc' stroke='#3d6a99'/><line x1='7.5' y1='10' x2='14.5' y2='10' stroke='#3d6a99'/></svg>";
const ICON_QUERY: &str = "<svg viewBox='0 0 16 16' width='16' height='16'><rect x='1.5' y='2' width='13' height='12' rx='1' fill='#ffffff' stroke='#3d6a99'/><rect x='1.5' y='2' width='13' height='3' fill='#4f82b8'/><polygon points='6,7 11.5,9.5 6,12' fill='#2f9e44'/></svg>";
