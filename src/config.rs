use aes_gcm::{
    aead::{Aead, KeyInit},
    Aes256Gcm, Nonce,
};
use directories::ProjectDirs;
use once_cell::sync::Lazy;
use rand::RngCore;
use serde::{Deserialize, Serialize};
use std::fs;
use std::path::PathBuf;
use std::sync::Mutex;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ConnectionProfile {
    pub id: String,
    pub name: String,
    pub host: String,
    pub port: u16,
    pub username: String,
    pub password: String,
    pub default_database: String,
    pub ssl_mode: String,
    pub my_sql_bin_directory: String,
    pub command_timeout_seconds: u32,
    pub is_default: bool,
}

impl ConnectionProfile {
    pub fn display_address(&self) -> String {
        format!("{}@{}:{}", self.username, self.host, self.port)
    }
}

struct StoreState {
    loaded: bool,
    profiles: Vec<ConnectionProfile>,
    active_id: Option<String>,
    on_active_changed: Option<Box<dyn Fn(Option<ConnectionProfile>) + Send + Sync>>,
}

static STORE: Lazy<Mutex<StoreState>> = Lazy::new(|| {
    Mutex::new(StoreState {
        loaded: false,
        profiles: Vec::new(),
        active_id: None,
        on_active_changed: None,
    })
});

pub fn set_active_changed_callback<F>(cb: F)
where
    F: Fn(Option<ConnectionProfile>) + Send + Sync + 'static,
{
    if let Ok(mut st) = STORE.lock() {
        st.on_active_changed = Some(Box::new(cb));
    }
}

pub fn storage_dir() -> PathBuf {
    if let Some(proj) = ProjectDirs::from("com", "adriancs", "DatabaseNavigatorForMySQL") {
        proj.data_local_dir().to_path_buf()
    } else {
        std::env::current_dir()
            .unwrap_or_else(|_| PathBuf::from("."))
            .join("data")
    }
}

pub fn storage_file_path() -> PathBuf {
    storage_dir().join("connections.enc")
}

pub fn os_vault_label() -> &'static str {
    #[cfg(windows)]
    {
        "Windows Credential Manager (DPAPI) + AES-256-GCM"
    }
    #[cfg(target_os = "macos")]
    {
        "macOS Keychain + AES-256-GCM"
    }
    #[cfg(target_os = "linux")]
    {
        "Linux Secret Service + AES-256-GCM"
    }
    #[cfg(not(any(windows, target_os = "macos", target_os = "linux")))]
    {
        "OS Keyring + AES-256-GCM"
    }
}

pub fn current_os_account() -> String {
    let user = std::env::var("USERNAME")
        .or_else(|_| std::env::var("USER"))
        .unwrap_or_else(|_| "unknown".to_string());
    if let Ok(domain) = std::env::var("USERDOMAIN") {
        format!("{domain}\\{user}")
    } else {
        user
    }
}

pub fn current_machine_name() -> String {
    std::env::var("COMPUTERNAME")
        .or_else(|_| std::env::var("HOSTNAME"))
        .unwrap_or_else(|_| "local".to_string())
}

fn get_or_create_master_key() -> Result<[u8; 32], String> {
    let entry = keyring::Entry::new("DatabaseNavigatorForMySQL", "master_key_v1")
        .map_err(|e| format!("Keyring init failed: {e}"))?;

    match entry.get_password() {
        Ok(hex_str) => {
            if let Some(bytes) = decode_hex_32(&hex_str) {
                return Ok(bytes);
            }
        }
        Err(_) => {}
    }

    let mut key = [0u8; 32];
    rand::thread_rng().fill_bytes(&mut key);
    let hex_str = encode_hex(&key);
    entry
        .set_password(&hex_str)
        .map_err(|e| format!("Failed to store master key in OS vault: {e}"))?;
    Ok(key)
}

fn encode_hex(bytes: &[u8]) -> String {
    let mut s = String::with_capacity(bytes.len() * 2);
    for &b in bytes {
        s.push_str(&format!("{b:02x}"));
    }
    s
}

fn decode_hex_32(s: &str) -> Option<[u8; 32]> {
    let s = s.trim();
    if s.len() != 64 {
        return None;
    }
    let mut out = [0u8; 32];
    for i in 0..32 {
        out[i] = u8::from_str_radix(&s[i * 2..i * 2 + 2], 16).ok()?;
    }
    Some(out)
}

fn encrypt_bytes(plain: &[u8]) -> Result<Vec<u8>, String> {
    let key = get_or_create_master_key()?;
    let cipher = Aes256Gcm::new_from_slice(&key).map_err(|e| e.to_string())?;
    let mut nonce_bytes = [0u8; 12];
    rand::thread_rng().fill_bytes(&mut nonce_bytes);
    let nonce = Nonce::from_slice(&nonce_bytes);
    let ciphertext = cipher
        .encrypt(nonce, plain)
        .map_err(|e| format!("Encryption failed: {e}"))?;

    let mut out = Vec::with_capacity(12 + ciphertext.len());
    out.extend_from_slice(&nonce_bytes);
    out.extend_from_slice(&ciphertext);
    Ok(out)
}

fn decrypt_bytes(blob: &[u8]) -> Result<Vec<u8>, String> {
    if blob.len() < 13 {
        return Err("Encrypted file too short".to_string());
    }
    let key = get_or_create_master_key()?;
    let cipher = Aes256Gcm::new_from_slice(&key).map_err(|e| e.to_string())?;
    let nonce = Nonce::from_slice(&blob[..12]);
    cipher
        .decrypt(nonce, &blob[12..])
        .map_err(|e| format!("Decryption failed: {e}"))
}

fn ensure_loaded(st: &mut StoreState) {
    if st.loaded {
        return;
    }
    st.loaded = true;
    let path = storage_file_path();
    if !path.exists() {
        return;
    }
    if let Ok(raw) = fs::read(&path) {
        if let Ok(plain) = decrypt_bytes(&raw) {
            if let Ok(list) = serde_json::from_slice::<Vec<ConnectionProfile>>(&plain) {
                st.profiles = list;
            }
        }
    }
}

fn persist_locked(st: &StoreState) -> Result<(), String> {
    let dir = storage_dir();
    fs::create_dir_all(&dir).map_err(|e| format!("Could not create config dir: {e}"))?;
    let json = serde_json::to_vec(&st.profiles).map_err(|e| e.to_string())?;
    let encrypted = encrypt_bytes(&json)?;
    let path = storage_file_path();
    let tmp = path.with_extension("enc.tmp");
    fs::write(&tmp, &encrypted).map_err(|e| format!("Write failed: {e}"))?;
    let _ = fs::remove_file(&path);
    fs::rename(&tmp, &path).map_err(|e| format!("Rename failed: {e}"))?;
    Ok(())
}

pub fn get_all() -> Vec<ConnectionProfile> {
    let mut st = STORE.lock().unwrap();
    ensure_loaded(&mut st);
    st.profiles.clone()
}

pub fn get_by_id(id: &str) -> Option<ConnectionProfile> {
    if id.trim().is_empty() {
        return None;
    }
    let mut st = STORE.lock().unwrap();
    ensure_loaded(&mut st);
    st.profiles
        .iter()
        .find(|p| p.id.eq_ignore_ascii_case(id))
        .cloned()
}

pub fn get_active() -> Option<ConnectionProfile> {
    let mut st = STORE.lock().unwrap();
    ensure_loaded(&mut st);
    if let Some(ref aid) = st.active_id {
        if let Some(p) = st.profiles.iter().find(|p| p.id.eq_ignore_ascii_case(aid)) {
            return Some(p.clone());
        }
    }
    if let Some(p) = st.profiles.iter().find(|p| p.is_default).cloned() {
        st.active_id = Some(p.id.clone());
        return Some(p);
    }
    None
}

pub fn set_active(id: &str) -> bool {
    let activated = {
        let mut st = STORE.lock().unwrap();
        ensure_loaded(&mut st);
        if let Some(p) = st.profiles.iter().find(|p| p.id.eq_ignore_ascii_case(id)).cloned() {
            st.active_id = Some(p.id.clone());
            Some(p)
        } else {
            None
        }
    };

    if let Some(p) = activated {
        notify_active(Some(p));
        true
    } else {
        false
    }
}

pub fn save(mut incoming: ConnectionProfile, keep_existing_password_if_blank: bool) -> Result<ConnectionProfile, String> {
    let (saved, notify) = {
        let mut st = STORE.lock().unwrap();
        ensure_loaded(&mut st);

        if incoming.is_default {
            for p in &mut st.profiles {
                p.is_default = false;
            }
        }

        let existing_idx = if !incoming.id.trim().is_empty() {
            st.profiles
                .iter()
                .position(|p| p.id.eq_ignore_ascii_case(&incoming.id))
        } else {
            None
        };

        let mut active_updated = false;
        let saved_profile = if let Some(idx) = existing_idx {
            let ex = &mut st.profiles[idx];
            ex.name = incoming.name;
            ex.host = incoming.host;
            ex.port = incoming.port;
            ex.username = incoming.username;
            if !keep_existing_password_if_blank || !incoming.password.is_empty() {
                ex.password = incoming.password;
            }
            ex.default_database = incoming.default_database;
            ex.ssl_mode = if incoming.ssl_mode.trim().is_empty() {
                "Preferred".to_string()
            } else {
                incoming.ssl_mode
            };
            ex.my_sql_bin_directory = incoming.my_sql_bin_directory;
            ex.command_timeout_seconds = incoming.command_timeout_seconds.max(5);
            ex.is_default = incoming.is_default;
            let cloned = ex.clone();
            if st.active_id.as_deref() == Some(cloned.id.as_str()) {
                active_updated = true;
            }
            cloned
        } else {
            let mut rnd = [0u8; 16];
            rand::thread_rng().fill_bytes(&mut rnd);
            incoming.id = encode_hex(&rnd);
            if st.profiles.is_empty() {
                incoming.is_default = true;
            }
            if st.active_id.is_none() {
                st.active_id = Some(incoming.id.clone());
                active_updated = true;
            }
            let cloned = incoming.clone();
            st.profiles.push(incoming);
            cloned
        };

        persist_locked(&st)?;
        (saved_profile, active_updated)
    };

    if notify {
        notify_active(Some(saved.clone()));
    }
    Ok(saved)
}

pub fn delete(id: &str) -> Result<bool, String> {
    if id.trim().is_empty() {
        return Ok(false);
    }
    let (removed, active_changed, new_active) = {
        let mut st = STORE.lock().unwrap();
        ensure_loaded(&mut st);
        let pos = st.profiles.iter().position(|p| p.id.eq_ignore_ascii_case(id));
        if let Some(idx) = pos {
            st.profiles.remove(idx);
            let mut changed = false;
            let mut next = None;
            if st.active_id.as_deref().map(|a| a.eq_ignore_ascii_case(id)).unwrap_or(false) {
                next = st.profiles.first().cloned();
                st.active_id = next.as_ref().map(|p| p.id.clone());
                changed = true;
            }
            persist_locked(&st)?;
            (true, changed, next)
        } else {
            (false, false, None)
        }
    };

    if active_changed {
        notify_active(new_active);
    }
    Ok(removed)
}

fn notify_active(p: Option<ConnectionProfile>) {
    if let Ok(st) = STORE.lock() {
        if let Some(ref cb) = st.on_active_changed {
            cb(p);
        }
    }
}
