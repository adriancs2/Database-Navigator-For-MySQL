using System;
using System.Collections.Generic;
using System.Text;
using cshttp;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class ConnectionsPageApi
    {
        public static void HandleRequest()
        {
            string action = ApiHelper.Param("action").Trim().ToLowerInvariant();
            try
            {
                switch (action)
                {
                    case "save":           Save(connectAfter: false); break;
                    case "save-connect":   Save(connectAfter: true); break;
                    case "test":           Test(); break;
                    case "connect":        Connect(); break;
                    case "delete":         Delete(); break;
                    case "browse-bindir":  BrowseBinDir(); break;
                    case "list-html":
                        var all = ConnectionConfigStore.GetAll();
                        var active = ConnectionConfigStore.GetActive();
                        ApiHelper.WriteHtml(RenderConnectionListHtml(all, active?.Id));
                        break;
                    default:
                        ApiHelper.WriteError("Unknown action: " + action, 400);
                        break;
                }
            }
            catch (Exception ex)
            {
                ApiHelper.WriteError(ex.Message, 500);
            }
        }

        private static void Save(bool connectAfter)
        {
            string id = ApiHelper.Param("id").Trim();
            string name = ApiHelper.Param("name").Trim();
            string host = ApiHelper.Param("host").Trim();
            uint port = (uint)Math.Max(1, Math.Min(65535, ApiHelper.ParamInt("port", 3306)));
            string username = ApiHelper.Param("username").Trim();
            string password = ApiHelper.Param("password");
            string defaultDb = ApiHelper.Param("default_db").Trim();
            string sslMode = ApiHelper.Param("ssl_mode", "Preferred").Trim();
            string binDir = ApiHelper.Param("bin_dir").Trim();
            int timeout = Math.Max(5, ApiHelper.ParamInt("timeout", 60));
            bool isDefault = ApiHelper.ParamBool("is_default", false);

            if (string.IsNullOrWhiteSpace(host))
            {
                ApiHelper.WriteError("Server host is required.");
                return;
            }
            if (string.IsNullOrWhiteSpace(name))
                name = $"{username}@{host}:{port}";

            var profile = new obConnectionProfile
            {
                Id = id,
                Name = name,
                Host = host,
                Port = port,
                Username = username,
                Password = password,
                DefaultDatabase = defaultDb,
                SslMode = sslMode,
                MySqlBinDirectory = binDir,
                CommandTimeoutSeconds = timeout,
                IsDefault = isDefault
            };

            var saved = ConnectionConfigStore.Save(profile, keepExistingPasswordIfBlank: !string.IsNullOrEmpty(id));

            if (connectAfter)
                ConnectionConfigStore.SetActive(saved.Id);

            ApiHelper.WriteSuccess(connectAfter ? "Saved (DPAPI encrypted) and connected." : "Connection saved and encrypted with Windows DPAPI.", new
            {
                saved.Id,
                saved.Name
            });
        }

        private static void Test()
        {
            string id = ApiHelper.Param("id").Trim();
            string password = ApiHelper.Param("password");

            if (!string.IsNullOrEmpty(id) && string.IsNullOrEmpty(password))
            {
                var existing = ConnectionConfigStore.GetById(id);
                if (existing != null)
                    password = existing.Password;
            }

            var probe = new obConnectionProfile
            {
                Host = ApiHelper.Param("host", "localhost").Trim(),
                Port = (uint)Math.Max(1, Math.Min(65535, ApiHelper.ParamInt("port", 3306))),
                Username = ApiHelper.Param("username", "root").Trim(),
                Password = password,
                DefaultDatabase = ApiHelper.Param("default_db").Trim(),
                SslMode = ApiHelper.Param("ssl_mode", "Preferred").Trim(),
                CommandTimeoutSeconds = 10
            };

            var res = MySqlService.TestConnection(probe);
            if (res.Success)
                ApiHelper.WriteSuccess(res.Message, res);
            else
                ApiHelper.WriteError(res.Message);
        }

        private static void Connect()
        {
            string id = ApiHelper.Param("id").Trim();
            if (!ConnectionConfigStore.SetActive(id))
            {
                ApiHelper.WriteError("Connection profile not found.");
                return;
            }
            ApiHelper.WriteSuccess("Active connection switched.");
        }

        private static void Delete()
        {
            string id = ApiHelper.Param("id").Trim();
            if (!ConnectionConfigStore.Delete(id))
            {
                ApiHelper.WriteError("Connection profile not found.");
                return;
            }
            ApiHelper.WriteSuccess("Connection deleted.");
        }

        private static void BrowseBinDir()
        {
            string initial = ApiHelper.Param("initial").Trim();
            string folder = NativeUi.BrowseFolder("Select MySQL bin directory (containing mysql.exe and mysqldump.exe)", initial);
            if (string.IsNullOrEmpty(folder))
            {
                ApiHelper.WriteSuccess("Cancelled", new { path = "" });
                return;
            }
            ApiHelper.WriteSuccess("Folder selected", new { path = folder });
        }

        public static string RenderConnectionListHtml(List<obConnectionProfile> profiles, string activeId)
        {
            if (profiles == null || profiles.Count == 0)
            {
                return @"
<div class='empty-box'>
    No saved connections yet.<br>
    Fill in the form on the right and click <strong>Save Encrypted</strong>.
</div>";
            }

            var sb = new StringBuilder();
            for (int i = 0; i < profiles.Count; i++)
            {
                var p = profiles[i];
                bool isActive = !string.IsNullOrEmpty(activeId) &&
                                string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase);

                string idAttr = WebApp.HtmlAttributeEncode(p.Id);
                string nameEnc = WebApp.HtmlEncode(p.Name);
                string addrEnc = WebApp.HtmlEncode(p.DisplayAddress);
                string dbBadge = string.IsNullOrWhiteSpace(p.DefaultDatabase)
                    ? ""
                    : $"<span class='badge badge-gray'>{WebApp.HtmlEncode(p.DefaultDatabase)}</span>";
                string defBadge = p.IsDefault ? "<span class='badge badge-blue'>Default</span>" : "";
                string actBadge = isActive ? "<span class='badge badge-green'>Active</span>" : "";
                string cls = isActive ? "conn-card active" : "conn-card";

                sb.Append($@"
<div class='{cls}' data-id='{idAttr}'>
    <div class='conn-card-top'>
        <strong class='conn-card-name'>{nameEnc}</strong>
        <div class='conn-badges'>{actBadge}{defBadge}{dbBadge}</div>
    </div>
    <div class='conn-card-addr'>{addrEnc}</div>
    <div class='conn-card-actions'>
        <button type='button' class='btn-classic btn-xs btn-conn-use' data-id='{idAttr}'><i class='fa-solid fa-link' aria-hidden='true'></i>Connect</button>
        <button type='button' class='btn-classic btn-xs btn-conn-edit' data-id='{idAttr}'><i class='fa-solid fa-pen' aria-hidden='true'></i>Edit</button>
    </div>
</div>");
            }
            return sb.ToString();
        }
    }
}
