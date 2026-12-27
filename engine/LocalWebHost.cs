using System;
using System.Net;
using System.Security.Cryptography;
using cshttp;
using DatabaseNavigatorForMySQL.RH;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>
    /// Embedded cshttp server on 127.0.0.1 and an OS-assigned port. Every request must carry the
    /// per-launch token, so other local processes and websites cannot reach the database APIs.
    /// </summary>
    public sealed class LocalWebHost : IDisposable
    {
        public const string TokenHeader = "X-App-Token";

        private HttpServer _server;

        public string BaseUrl { get; private set; }
        public string TokenCookie { get; private set; }
        public string Token { get; } = NewToken();

        private static string NewToken()
        {
            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return FrameworkCompat.ToHex(bytes);
        }

        public void Start()
        {
            var options = new ServerOptions
            {
                ContentRoot = AppPaths.WebRoot,           // WebApp.MapPath and StaticAsset resolve here
                ShutdownTimeout = TimeSpan.FromSeconds(3) // default 30 s could freeze the window on close
            };
            options.ListenHttp(IPAddress.Loopback, 0);    // never IPAddress.Any; 0 = free port
            _server = new HttpServer(options);
            _server.Start(_ => OnRequest());
            int port = _server.LocalEndpoints[0].Port;
            BaseUrl = "http://127.0.0.1:" + port;
            TokenCookie = "app_token_" + port;            // cookies ignore ports, so scope the name per instance
        }

        private void OnRequest()
        {
            try
            {
                string token = Request.Cookies[TokenCookie]?.Value ?? Request.Headers[TokenHeader];
                if (token != Token) { ApiHelper.WriteError("Forbidden", 403); return; }

                string path = Request.Path.ToLowerInvariant().Trim().TrimEnd('/');
                if (string.IsNullOrEmpty(path)) path = "/";

                if (path.StartsWith("/assets/"))
                {
                    if (!StaticFiles.TryServe("/assets/", "assets"))
                        ApiHelper.WriteHtml("<h1>404 Not Found</h1>", 404);
                    return;
                }

                switch (path)
                {
                    case "/":
                        ApiHelper.Redirect(ConnectionConfigStore.GetActive() == null ? "/connections" : "/catalogs");
                        return;

                    case "/connections":     ConnectionsPage.HandleRequest();     return;
                    case "/connectionsapi":  ConnectionsPageApi.HandleRequest();  return;
                    case "/catalogs":        CatalogsPage.HandleRequest();        return;
                    case "/catalogsapi":     CatalogsPageApi.HandleRequest();     return;
                    case "/table-editor":    TableEditorPage.HandleRequest();     return;
                    case "/table-editorapi": TableEditorPageApi.HandleRequest();  return;
                    case "/query":           QueryBrowserPage.HandleRequest();    return;
                    case "/queryapi":        QueryBrowserPageApi.HandleRequest(); return;
                    case "/backup":          BackupPage.HandleRequest();          return;
                    case "/backupapi":       BackupPageApi.HandleRequest();       return;
                    case "/restore":         RestorePage.HandleRequest();         return;
                    case "/restoreapi":      RestorePageApi.HandleRequest();      return;

                    case "/server-info":
                    case "/variables":
                    case "/users":
                    case "/processlist":
                    case "/health":
                        ServerInfoPage.HandleRequest(path.Substring(1));
                        return;
                }
                ApiHelper.WriteHtml("<h1>404 Not Found</h1>", 404);
            }
            catch (HttpResponseEndException) { throw; }   // Response.End() / Redirect(), not an error
            catch (Exception ex)
            {
                if (!Response.HeadersWritten) Response.ClearContent();
                ApiHelper.WriteError(ex.Message, 500);
            }
        }

        public void Dispose() { _server?.Dispose(); }
    }
}
