fn main() {
    #[cfg(windows)]
    {
        if std::path::Path::new("app.ico").exists() {
            let mut res = winresource::WindowsResource::new();
            res.set_icon("app.ico");
            res.set("ProductName", "Database Navigator for MySQL");
            res.set("FileDescription", "Database Navigator for MySQL");
            let _ = res.compile();
        }
    }
}
