using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DatabaseNavigatorForMySQL.engine.Models;
using Newtonsoft.Json;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>
    /// Stores and loads MySQL server connection profiles encrypted with Windows DPAPI
    /// (DataProtectionScope.CurrentUser). The resulting file can only be decrypted on
    /// this Windows machine under the same Windows user account.
    /// </summary>
    public static class ConnectionConfigStore
    {
        private static readonly object _lock = new object();

        // Application-specific additional entropy mixed into DPAPI protection.
        private static readonly byte[] AppEntropy = Encoding.UTF8.GetBytes("DatabaseNavigatorForMySQL::DPAPI::v1");

        private static List<obConnectionProfile> _profiles;
        private static string _activeConnectionId;

        public static string StorageFilePath => Path.Combine(AppPaths.DataDir, "connections.dpapi");
        public static string CurrentWindowsAccount => $"{Environment.UserDomainName}\\{Environment.UserName}";

        public static string CurrentMachineName => Environment.MachineName;

        public static event Action<obConnectionProfile> ActiveConnectionChanged;

        public static List<obConnectionProfile> GetAll()
        {
            lock (_lock)
            {
                EnsureLoaded();
                var copy = new List<obConnectionProfile>(_profiles.Count);
                for (int i = 0; i < _profiles.Count; i++)
                    copy.Add(Clone(_profiles[i]));
                return copy;
            }
        }

        public static obConnectionProfile GetById(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            lock (_lock)
            {
                EnsureLoaded();
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                        return Clone(_profiles[i]);
                }
                return null;
            }
        }

        public static obConnectionProfile GetActive()
        {
            lock (_lock)
            {
                EnsureLoaded();
                if (!string.IsNullOrEmpty(_activeConnectionId))
                {
                    for (int i = 0; i < _profiles.Count; i++)
                    {
                        if (string.Equals(_profiles[i].Id, _activeConnectionId, StringComparison.OrdinalIgnoreCase))
                            return Clone(_profiles[i]);
                    }
                }

                // Fall back to default profile if one exists
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (_profiles[i].IsDefault)
                    {
                        _activeConnectionId = _profiles[i].Id;
                        return Clone(_profiles[i]);
                    }
                }

                return null;
            }
        }

        public static bool SetActive(string id)
        {
            obConnectionProfile activated = null;
            lock (_lock)
            {
                EnsureLoaded();
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        _activeConnectionId = _profiles[i].Id;
                        activated = Clone(_profiles[i]);
                        break;
                    }
                }
            }

            if (activated != null)
            {
                ActiveConnectionChanged?.Invoke(activated);
                return true;
            }
            return false;
        }

        public static obConnectionProfile Save(obConnectionProfile incoming, bool keepExistingPasswordIfBlank)
        {
            obConnectionProfile saved;
            bool activeUpdated = false;

            lock (_lock)
            {
                EnsureLoaded();

                obConnectionProfile existing = null;
                if (!string.IsNullOrWhiteSpace(incoming.Id))
                {
                    for (int i = 0; i < _profiles.Count; i++)
                    {
                        if (string.Equals(_profiles[i].Id, incoming.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            existing = _profiles[i];
                            break;
                        }
                    }
                }

                if (incoming.IsDefault)
                {
                    for (int i = 0; i < _profiles.Count; i++)
                        _profiles[i].IsDefault = false;
                }

                if (existing == null)
                {
                    var created = Clone(incoming);
                    created.Id = Guid.NewGuid().ToString("N");
                    created.UpdatedAtUtc = DateTime.UtcNow;
                    if (_profiles.Count == 0)
                        created.IsDefault = true;
                    _profiles.Add(created);
                    saved = Clone(created);

                    if (string.IsNullOrEmpty(_activeConnectionId))
                    {
                        _activeConnectionId = created.Id;
                        activeUpdated = true;
                    }
                }
                else
                {
                    existing.Name = incoming.Name;
                    existing.Host = incoming.Host;
                    existing.Port = incoming.Port;
                    existing.Username = incoming.Username;
                    if (!keepExistingPasswordIfBlank || !string.IsNullOrEmpty(incoming.Password))
                        existing.Password = incoming.Password ?? "";
                    existing.DefaultDatabase = incoming.DefaultDatabase ?? "";
                    existing.SslMode = string.IsNullOrWhiteSpace(incoming.SslMode) ? "Preferred" : incoming.SslMode;
                    existing.MySqlBinDirectory = incoming.MySqlBinDirectory ?? "";
                    existing.CommandTimeoutSeconds = incoming.CommandTimeoutSeconds > 0 ? incoming.CommandTimeoutSeconds : 60;
                    existing.IsDefault = incoming.IsDefault;
                    existing.UpdatedAtUtc = DateTime.UtcNow;

                    saved = Clone(existing);
                    if (string.Equals(_activeConnectionId, existing.Id, StringComparison.OrdinalIgnoreCase))
                        activeUpdated = true;
                }

                PersistLocked();
            }

            if (activeUpdated)
                ActiveConnectionChanged?.Invoke(saved);

            return saved;
        }

        public static bool Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;

            bool removed = false;
            obConnectionProfile newActive = null;
            bool activeChanged = false;

            lock (_lock)
            {
                EnsureLoaded();
                for (int i = 0; i < _profiles.Count; i++)
                {
                    if (string.Equals(_profiles[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        _profiles.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }

                if (removed)
                {
                    if (string.Equals(_activeConnectionId, id, StringComparison.OrdinalIgnoreCase))
                    {
                        _activeConnectionId = _profiles.Count > 0 ? _profiles[0].Id : null;
                        newActive = _profiles.Count > 0 ? Clone(_profiles[0]) : null;
                        activeChanged = true;
                    }
                    PersistLocked();
                }
            }

            if (activeChanged)
                ActiveConnectionChanged?.Invoke(newActive);

            return removed;
        }

        /// <summary>Drops the in-memory copy so the next call reads and decrypts the file again.</summary>
        public static void Reload()
        {
            lock (_lock) { _profiles = null; }
        }

        private static void EnsureLoaded()
        {
            if (_profiles != null) return;
            _profiles = new List<obConnectionProfile>();

            if (!File.Exists(StorageFilePath))
                return;

            try
            {
                byte[] encryptedBytes = File.ReadAllBytes(StorageFilePath);
                if (encryptedBytes.Length == 0) return;

                byte[] plainBytes = ProtectedData.Unprotect(
                    encryptedBytes,
                    AppEntropy,
                    DataProtectionScope.CurrentUser);

                string json = Encoding.UTF8.GetString(plainBytes);
                var list = JsonConvert.DeserializeObject<List<obConnectionProfile>>(json);
                if (list != null)
                    _profiles = list;
            }
            catch (CryptographicException)
            {
                // Encrypted on a different machine or Windows user profile, or corrupted.
                // Never crash the app; keep the unreadable file aside and start with an empty list.
                KeepUnreadableFile();
                _profiles = new List<obConnectionProfile>();
            }
            catch
            {
                KeepUnreadableFile();
                _profiles = new List<obConnectionProfile>();
            }
        }

        // Without this copy, the next save would overwrite connections that might still be recoverable.
        private static void KeepUnreadableFile()
        {
            try { File.Copy(StorageFilePath, StorageFilePath + ".unreadable-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); }
            catch { }
        }

        private static void PersistLocked()
        {
            string json = JsonConvert.SerializeObject(_profiles, Formatting.None);
            byte[] plainBytes = Encoding.UTF8.GetBytes(json);

            // Windows DPAPI with CurrentUser scope: tied to this Windows user profile on this machine.
            byte[] encryptedBytes = ProtectedData.Protect(
                plainBytes,
                AppEntropy,
                DataProtectionScope.CurrentUser);

            string tempPath = StorageFilePath + ".tmp";
            File.WriteAllBytes(tempPath, encryptedBytes);
            FrameworkCompat.MoveReplace(tempPath, StorageFilePath);
        }

        private static obConnectionProfile Clone(obConnectionProfile p)
        {
            return new obConnectionProfile
            {
                Id = p.Id,
                Name = p.Name,
                Host = p.Host,
                Port = p.Port,
                Username = p.Username,
                Password = p.Password,
                DefaultDatabase = p.DefaultDatabase,
                SslMode = p.SslMode,
                MySqlBinDirectory = p.MySqlBinDirectory,
                CommandTimeoutSeconds = p.CommandTimeoutSeconds,
                IsDefault = p.IsDefault,
                UpdatedAtUtc = p.UpdatedAtUtc
            };
        }
    }
}
