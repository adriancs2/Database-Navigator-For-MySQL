using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Windows.Forms;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;

namespace DatabaseNavigatorForMySQL
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
                return SelfTest();

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (var host = new LocalWebHost())
            {
                host.Start();
                Application.Run(new MainForm(host));
            }
            return 0;
        }

        /// <summary>Headless check. Uses a temporary data folder, never the user's saved connections.</summary>
        private static int SelfTest()
        {
            string log = Path.Combine(Path.GetTempPath(), "DatabaseNavigatorForMySQL_selftest.txt");
            string dataDir = Path.Combine(Path.GetTempPath(), "dbnav_selftest_" + Guid.NewGuid().ToString("N"));
            try
            {
                AppPaths.UseDataDir(dataDir);

                string secret = "SelfTest_" + Guid.NewGuid().ToString("N");
                var saved = ConnectionConfigStore.Save(new obConnectionProfile { Name = "__selftest__", Password = secret }, false);
                if (Encoding.UTF8.GetString(File.ReadAllBytes(ConnectionConfigStore.StorageFilePath)).Contains(secret))
                    throw new Exception("Plaintext password leaked into the connection store.");
                ConnectionConfigStore.Reload();
                if (ConnectionConfigStore.GetById(saved.Id)?.Password != secret)
                    throw new Exception("DPAPI round trip failed.");
                ConnectionConfigStore.Delete(saved.Id);

                using (var host = new LocalWebHost())
                using (var http = new HttpClient())
                {
                    host.Start();
                    Expect(http, host.BaseUrl + "/connections", 403, null); // no token = refused
                    Expect(http, host.BaseUrl + "/assets/js/site.js", 403, null);

                    http.DefaultRequestHeaders.Add(LocalWebHost.TokenHeader, host.Token);
                    Expect(http, host.BaseUrl + "/", 200, "Windows User Profile Encryption");
                    Expect(http, host.BaseUrl + "/assets/css/site.css", 200, ".app-shell");
                    Expect(http, host.BaseUrl + "/assets/js/site.js", 200, "apiPost");
                    Expect(http, host.BaseUrl + "/assets/js/query-browser.js", 200, "Copy Row as CSV");
                    Expect(http, host.BaseUrl + "/assets/fontawesome/css/all.min.css", 200, "fa-solid-900.woff2");
                    Expect(http, host.BaseUrl + "/assets/fontawesome/webfonts/fa-solid-900.woff2", 200, null);
                    Expect(http, host.BaseUrl + "/assets/..%2f..%2fDatabaseNavigatorForMySQL.dll", 404, null);
                    Expect(http, host.BaseUrl + "/nope", 404, null);
                    ExpectPost(http, host.BaseUrl + "/connectionsapi", new Dictionary<string, string> { ["action"] = "list-html" }, 200, "No saved connections");
                    ExpectPost(http, host.BaseUrl + "/queryapi", new Dictionary<string, string> { ["action"] = "execute" }, 400, "\"success\":false");
                }
                File.WriteAllText(log, "OK");
                return 0;
            }
            catch (Exception ex) { File.WriteAllText(log, ex.ToString()); return 1; }
            finally { try { Directory.Delete(dataDir, true); } catch { } }
        }

        private static void Expect(HttpClient http, string url, int status, string contains)
        {
            using (var r = http.GetAsync(url).Result)
                AssertResponse(url, r, status, contains);
        }

        private static void ExpectPost(HttpClient http, string url, Dictionary<string, string> form, int status, string contains)
        {
            using (var content = new FormUrlEncodedContent(form))
            using (var r = http.PostAsync(url, content).Result)
                AssertResponse(url, r, status, contains);
        }

        private static void AssertResponse(string url, HttpResponseMessage r, int status, string contains)
        {
            string body = r.Content.ReadAsStringAsync().Result;
            if ((int)r.StatusCode != status) throw new Exception(url + " returned " + (int)r.StatusCode + ", expected " + status);
            if (contains != null && !body.Contains(contains)) throw new Exception(url + " is missing: " + contains);
        }
    }
}
