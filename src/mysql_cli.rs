use crate::config::ConnectionProfile;
use crate::mysql_service::{escape_identifier, execute_non_query};
use rand::RngCore;
use std::fs::{self, File};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

#[cfg(windows)]
use std::os::windows::process::CommandExt;

pub struct CliResult {
    pub success: bool,
    pub summary: String,
}

pub fn format_bytes(bytes: u64) -> String {
    if bytes < 1024 {
        format!("{bytes} B")
    } else if bytes < 1024 * 1024 {
        format!("{:.1} kB", bytes as f64 / 1024.0)
    } else if bytes < 1024 * 1024 * 1024 {
        format!("{:.1} MB", bytes as f64 / (1024.0 * 1024.0))
    } else {
        format!("{:.2} GB", bytes as f64 / (1024.0 * 1024.0 * 1024.0))
    }
}

pub fn find_binary(base_name: &str, configured_dir: &str) -> Option<PathBuf> {
    let exe_name = if cfg!(windows) && !base_name.ends_with(".exe") {
        format!("{base_name}.exe")
    } else {
        base_name.to_string()
    };

    if !configured_dir.trim().is_empty() {
        let p = Path::new(configured_dir.trim()).join(&exe_name);
        if p.is_file() {
            return Some(p);
        }
    }

    if let Ok(path_env) = std::env::var("PATH") {
        for dir in std::env::split_paths(&path_env) {
            let p = dir.join(&exe_name);
            if p.is_file() {
                return Some(p);
            }
        }
    }

    #[cfg(windows)]
    let roots: &[&str] = &[
        r"C:\Program Files\MySQL",
        r"C:\Program Files (x86)\MySQL",
        r"C:\mysql",
        r"D:\mysql",
        r"C:\xampp\mysql",
        r"C:\wamp64\bin\mysql",
        r"C:\laragon\bin\mysql",
    ];
    #[cfg(not(windows))]
    let roots: &[&str] = &[
        "/opt/homebrew/bin",
        "/usr/local/mysql/bin",
        "/usr/local/bin",
        "/usr/bin",
    ];

    for root in roots {
        let r = Path::new(root);
        if !r.exists() {
            continue;
        }
        let direct = r.join(&exe_name);
        if direct.is_file() {
            return Some(direct);
        }
        let bin_direct = r.join("bin").join(&exe_name);
        if bin_direct.is_file() {
            return Some(bin_direct);
        }
        if let Ok(entries) = fs::read_dir(r) {
            let mut dirs: Vec<PathBuf> = entries
                .filter_map(|e| e.ok())
                .map(|e| e.path())
                .filter(|p| p.is_dir())
                .collect();
            dirs.sort();
            dirs.reverse();
            for sub in dirs {
                let cand = sub.join("bin").join(&exe_name);
                if cand.is_file() {
                    return Some(cand);
                }
            }
        }
    }

    None
}

fn write_defaults_file(profile: &ConnectionProfile) -> Result<PathBuf, String> {
    let mut rnd = [0u8; 8];
    rand::thread_rng().fill_bytes(&mut rnd);
    let mut hex = String::with_capacity(16);
    for b in rnd {
        hex.push_str(&format!("{b:02x}"));
    }
    let path = std::env::temp_dir().join(format!("dbnav_mysql_{hex}.cnf"));
    let host = if profile.host.trim().is_empty() {
        "localhost"
    } else {
        profile.host.trim()
    };
    let port = if profile.port == 0 { 3306 } else { profile.port };
    let mut content = format!("[client]\nhost={host}\nport={port}\n");
    if !profile.username.is_empty() {
        content.push_str(&format!("user={}\n", quote_cnf(&profile.username)));
    }
    if !profile.password.is_empty() {
        content.push_str(&format!("password={}\n", quote_cnf(&profile.password)));
    }
    fs::write(&path, content.as_bytes()).map_err(|e| format!("Failed writing temp defaults file: {e}"))?;
    Ok(path)
}

fn quote_cnf(v: &str) -> String {
    format!("\"{}\"", v.replace('\\', "\\\\").replace('"', "\\\""))
}

fn clean_stderr(stderr: &str) -> String {
    stderr
        .lines()
        .map(str::trim)
        .filter(|l| !l.is_empty())
        .filter(|l| !l.to_ascii_lowercase().contains("using a password on the command line"))
        .collect::<Vec<_>>()
        .join("\n")
}

pub fn run_backup(
    profile: &ConnectionProfile,
    database: &str,
    tables: &[String],
    output_file: &str,
    single_transaction: bool,
    add_drop_table: bool,
    no_data: bool,
    no_create_info: bool,
    routines: bool,
    triggers: bool,
) -> CliResult {
    let Some(exe) = find_binary("mysqldump", &profile.my_sql_bin_directory) else {
        return CliResult {
            success: false,
            summary: "mysqldump could not be located. Set the MySQL Bin Directory in Server Connections.".to_string(),
        };
    };

    let out_path = PathBuf::from(output_file);
    if let Some(parent) = out_path.parent() {
        let _ = fs::create_dir_all(parent);
    }

    let defaults_file = match write_defaults_file(profile) {
        Ok(p) => p,
        Err(e) => return CliResult { success: false, summary: e },
    };

    let mut cmd = Command::new(&exe);
    #[cfg(windows)]
    cmd.creation_flags(0x08000000); // CREATE_NO_WINDOW

    cmd.arg(format!("--defaults-extra-file={}", defaults_file.display()));
    if single_transaction {
        cmd.arg("--single-transaction");
    }
    if no_data {
        cmd.arg("--no-data");
    }
    if no_create_info {
        cmd.arg("--no-create-info");
    }
    cmd.arg(if add_drop_table { "--add-drop-table" } else { "--skip-add-drop-table" });
    if routines {
        cmd.arg("--routines");
    }
    cmd.arg(if triggers { "--triggers" } else { "--skip-triggers" });
    cmd.arg("--default-character-set=utf8mb4");
    cmd.arg("--hex-blob");
    cmd.arg(format!("--result-file={}", out_path.display()));
    cmd.arg(database);
    for t in tables {
        if !t.trim().is_empty() {
            cmd.arg(t.trim());
        }
    }

    let output = cmd.output();
    let _ = fs::remove_file(&defaults_file);

    match output {
        Ok(o) => {
            let err = clean_stderr(&String::from_utf8_lossy(&o.stderr));
            if !o.status.success() {
                return CliResult {
                    success: false,
                    summary: format!("mysqldump failed ({}): {err}", o.status),
                };
            }
            match fs::metadata(&out_path) {
                Ok(meta) => CliResult {
                    success: true,
                    summary: format!(
                        "Backup completed: {} ({})",
                        out_path.display(),
                        format_bytes(meta.len())
                    ),
                },
                Err(_) => CliResult {
                    success: false,
                    summary: "mysqldump exited 0 but output file was not found.".to_string(),
                },
            }
        }
        Err(e) => CliResult {
            success: false,
            summary: format!("Failed to start mysqldump: {e}"),
        },
    }
}

pub fn run_restore(
    profile: &ConnectionProfile,
    input_file: &str,
    target_schema: &str,
    use_original_schema: bool,
    create_database: bool,
    ignore_errors: bool,
    charset: &str,
) -> CliResult {
    let in_path = Path::new(input_file);
    if !in_path.is_file() {
        return CliResult {
            success: false,
            summary: "Backup SQL file not found.".to_string(),
        };
    }

    let Some(exe) = find_binary("mysql", &profile.my_sql_bin_directory) else {
        return CliResult {
            success: false,
            summary: "mysql client could not be located. Set the MySQL Bin Directory in Server Connections.".to_string(),
        };
    };

    if !use_original_schema && !target_schema.trim().is_empty() && create_database {
        let create_sql = format!(
            "CREATE DATABASE IF NOT EXISTS `{}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci",
            escape_identifier(target_schema.trim())
        );
        if let Err(e) = execute_non_query(profile, None, &create_sql) {
            return CliResult {
                success: false,
                summary: format!("Could not create target database: {e}"),
            };
        }
    }

    let defaults_file = match write_defaults_file(profile) {
        Ok(p) => p,
        Err(e) => return CliResult { success: false, summary: e },
    };

    let mut cmd = Command::new(&exe);
    #[cfg(windows)]
    cmd.creation_flags(0x08000000); // CREATE_NO_WINDOW

    cmd.arg(format!("--defaults-extra-file={}", defaults_file.display()));
    let cs = if charset.trim().is_empty() { "utf8mb4" } else { charset.trim() };
    cmd.arg(format!("--default-character-set={cs}"));
    if ignore_errors {
        cmd.arg("--force");
    }
    if !use_original_schema && !target_schema.trim().is_empty() {
        cmd.arg(target_schema.trim());
    }
    cmd.stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());

    let mut child = match cmd.spawn() {
        Ok(c) => c,
        Err(e) => {
            let _ = fs::remove_file(&defaults_file);
            return CliResult {
                success: false,
                summary: format!("Failed to start mysql: {e}"),
            };
        }
    };

    let mut detected = "UTF-8";
    if let Some(mut stdin) = child.stdin.take() {
        if let Ok(mut f) = File::open(in_path) {
            let mut raw = Vec::new();
            let _ = f.read_to_end(&mut raw);
            if raw.starts_with(&[0xEF, 0xBB, 0xBF]) {
                detected = "UTF-8 (BOM stripped)";
                let _ = stdin.write_all(&raw[3..]);
            } else if raw.starts_with(&[0xFF, 0xFE]) && raw.len() >= 2 {
                detected = "UTF-16 LE";
                let u16s: Vec<u16> = raw[2..]
                    .chunks_exact(2)
                    .map(|c| u16::from_le_bytes([c[0], c[1]]))
                    .collect();
                let s = String::from_utf16_lossy(&u16s);
                let _ = stdin.write_all(s.as_bytes());
            } else if raw.starts_with(&[0xFE, 0xFF]) && raw.len() >= 2 {
                detected = "UTF-16 BE";
                let u16s: Vec<u16> = raw[2..]
                    .chunks_exact(2)
                    .map(|c| u16::from_be_bytes([c[0], c[1]]))
                    .collect();
                let s = String::from_utf16_lossy(&u16s);
                let _ = stdin.write_all(s.as_bytes());
            } else {
                let _ = stdin.write_all(&raw);
            }
        }
    }

    let output = child.wait_with_output();
    let _ = fs::remove_file(&defaults_file);

    match output {
        Ok(o) => {
            let err = clean_stderr(&String::from_utf8_lossy(&o.stderr));
            if !o.status.success() {
                return CliResult {
                    success: false,
                    summary: format!("Restore failed ({}): {err}", o.status),
                };
            }
            let size = fs::metadata(in_path).map(|m| m.len()).unwrap_or(0);
            let mut msg = format!("Restore completed ({}, {detected})", format_bytes(size));
            if !err.is_empty() {
                msg.push_str("\nMessages:\n");
                msg.push_str(&err);
            }
            CliResult {
                success: true,
                summary: msg,
            }
        }
        Err(e) => CliResult {
            success: false,
            summary: format!("Restore process error: {e}"),
        },
    }
}
