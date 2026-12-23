#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod config;
mod handlers;
mod mysql_cli;
mod mysql_service;
mod web_util;

use config::ConnectionProfile;
use rusthttp::{HttpServer, ServerOptions};
use std::io::{Read, Write};
use std::net::TcpStream;
use tao::dpi::LogicalSize;
use tao::event::{Event, WindowEvent};
use tao::event_loop::{ControlFlow, EventLoopBuilder};
use tao::window::{Icon, WindowBuilder};
use wry::WebViewBuilder;

enum AppEvent {
    UpdateTitle(String),
}

fn build_title(active: Option<&ConnectionProfile>) -> String {
    match active {
        Some(p) => format!(
            "Database Navigator for MySQL - Connection: {} ({})",
            p.display_address(),
            p.name
        ),
        None => "Database Navigator for MySQL - No Connection".to_string(),
    }
}

fn load_window_icon() -> Option<Icon> {
    let bytes: &[u8] = include_bytes!("../app.ico");
    let dir = ico::IconDir::read(std::io::Cursor::new(bytes)).ok()?;
    let entry = dir
        .entries()
        .iter()
        .find(|e| e.width() == 32)
        .or_else(|| dir.entries().first())?;
    let image = entry.decode().ok()?;
    Icon::from_rgba(image.rgba_data().to_vec(), image.width(), image.height()).ok()
}

fn run_self_test() -> i32 {
    // 1. Verify OS Keyring + AES-256-GCM encryption roundtrip
    let secret = "RustSelfTest_AES256GCM_Secret_99!";
    let saved = match config::save(
        ConnectionProfile {
            id: String::new(),
            name: "__selftest__".to_string(),
            host: "localhost".to_string(),
            port: 3306,
            username: "root".to_string(),
            password: secret.to_string(),
            default_database: String::new(),
            ssl_mode: "Preferred".to_string(),
            my_sql_bin_directory: String::new(),
            command_timeout_seconds: 60,
            is_default: false,
        },
        false,
    ) {
        Ok(p) => p,
        Err(e) => {
            eprintln!("FAIL save: {e}");
            return 1;
        }
    };

    let raw = std::fs::read(config::storage_file_path()).unwrap_or_default();
    if String::from_utf8_lossy(&raw).contains(secret) {
        eprintln!("FAIL: plaintext secret leaked into connections.enc!");
        let _ = config::delete(&saved.id);
        return 1;
    }

    let loaded = config::get_by_id(&saved.id);
    let _ = config::delete(&saved.id);
    if loaded.map(|p| p.password).as_deref() != Some(secret) {
        eprintln!("FAIL: decrypted password did not match!");
        return 1;
    }

    // 2. Verify embedded rusthttp server on 127.0.0.1:0
    let server = match HttpServer::bind(ServerOptions::new("127.0.0.1:0")) {
        Ok(s) => s,
        Err(e) => {
            eprintln!("FAIL bind: {e}");
            return 1;
        }
    };
    let handle = server.start(handlers::route);
    let addr = handle.local_addr();

    let ok = (|| -> Result<(), String> {
        for (path, expect) in [
            ("/connections", "OS User Profile Encryption"),
            ("/css/site.css", ".app-shell"),
            ("/js/query-browser.js", "Copy Row as CSV"),
        ] {
            let mut stream = TcpStream::connect(addr).map_err(|e| e.to_string())?;
            let req = format!("GET {path} HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
            stream.write_all(req.as_bytes()).map_err(|e| e.to_string())?;
            let mut resp = String::new();
            stream.read_to_string(&mut resp).map_err(|e| e.to_string())?;
            if !resp.starts_with("HTTP/1.1 200") || !resp.contains(expect) {
                return Err(format!("Route {path} did not return expected 200 content"));
            }
        }
        Ok(())
    })();

    handle.stop();
    match ok {
        Ok(()) => {
            println!("SELFTEST_OK");
            0
        }
        Err(e) => {
            eprintln!("FAIL http: {e}");
            1
        }
    }
}

fn main() {
    if std::env::args().any(|a| a.eq_ignore_ascii_case("--self-test")) {
        std::process::exit(run_self_test());
    }

    let server = HttpServer::bind(ServerOptions::new("127.0.0.1:0"))
        .expect("Failed to bind embedded rusthttp server");
    let server_handle = server.start(handlers::route);
    let base_url = format!("http://{}", server_handle.local_addr());

    let start_path = if config::get_active().is_none() {
        "/connections"
    } else {
        "/catalogs"
    };

    let event_loop = EventLoopBuilder::<AppEvent>::with_user_event().build();
    let proxy = event_loop.create_proxy();

    config::set_active_changed_callback(move |active| {
        let _ = proxy.send_event(AppEvent::UpdateTitle(build_title(active.as_ref())));
    });

    let mut win_builder = WindowBuilder::new()
        .with_title(build_title(config::get_active().as_ref()))
        .with_inner_size(LogicalSize::new(1280.0, 820.0))
        .with_min_inner_size(LogicalSize::new(920.0, 600.0));

    if let Some(ico) = load_window_icon() {
        win_builder = win_builder.with_window_icon(Some(ico));
    }

    let window = win_builder
        .build(&event_loop)
        .expect("Failed to create native window");

    let _webview = WebViewBuilder::new()
        .with_url(&format!("{base_url}{start_path}"))
        .with_devtools(true)
        .build(&window)
        .expect("Failed to initialize OS WebView");

    let mut handle_opt = Some(server_handle);

    event_loop.run(move |event, _, control_flow| {
        *control_flow = ControlFlow::Wait;
        match event {
            Event::UserEvent(AppEvent::UpdateTitle(new_title)) => {
                window.set_title(&new_title);
            }
            Event::WindowEvent {
                event: WindowEvent::CloseRequested,
                ..
            } => {
                if let Some(h) = handle_opt.take() {
                    h.stop();
                }
                *control_flow = ControlFlow::Exit;
            }
            _ => {}
        }
    });
}
