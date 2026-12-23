pub mod backup_restore;
pub mod catalogs;
pub mod connections;
pub mod query_browser;
pub mod server_info;
pub mod table_editor;

use crate::config;
use crate::web_util;
use rusthttp::HttpContext;

pub fn route(ctx: &mut HttpContext) {
    if web_util::try_serve_static(ctx) {
        return;
    }

    let raw_path = ctx.request.path().to_ascii_lowercase();
    let path = raw_path.trim_end_matches('/');
    let path = if path.is_empty() { "/" } else { path };

    match path {
        "/" => {
            if config::get_active().is_none() {
                ctx.response.redirect("/connections");
            } else {
                ctx.response.redirect("/catalogs");
            }
        }
        "/connections" => connections::handle_page(ctx),
        "/connectionsapi" => connections::handle_api(ctx),
        "/catalogs" => catalogs::handle_page(ctx),
        "/catalogsapi" => catalogs::handle_api(ctx),
        "/table-editor" => table_editor::handle_page(ctx),
        "/table-editorapi" => table_editor::handle_api(ctx),
        "/query" => query_browser::handle_page(ctx),
        "/queryapi" => query_browser::handle_api(ctx),
        "/backup" => backup_restore::handle_backup_page(ctx),
        "/backupapi" => backup_restore::handle_backup_api(ctx),
        "/restore" => backup_restore::handle_restore_page(ctx),
        "/restoreapi" => backup_restore::handle_restore_api(ctx),
        "/server-info" => server_info::handle_page(ctx, "server-info"),
        "/variables" => server_info::handle_page(ctx, "variables"),
        "/users" => server_info::handle_page(ctx, "users"),
        "/processlist" => server_info::handle_page(ctx, "processlist"),
        "/health" => server_info::handle_page(ctx, "health"),
        "/serverapi" => web_util::write_success(ctx, "OK", serde_json::Value::Null),
        _ => {
            ctx.response.status_code = 404;
            ctx.response.content_type = "text/html; charset=utf-8".to_string();
            ctx.response.write("<h3>404 - Page Not Found</h3>");
        }
    }
}
