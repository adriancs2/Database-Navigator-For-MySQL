using System;
using MySqlConnector;

namespace DatabaseNavigatorForMySQL.engine.Models
{
    /// <summary>
    /// Represents a saved MySQL server connection profile.
    /// Persisted exclusively as a DPAPI-encrypted blob bound to the current Windows user profile.
    /// </summary>
    public class obConnectionProfile
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Host { get; set; } = "localhost";
        public uint Port { get; set; } = 3306;
        public string Username { get; set; } = "root";
        public string Password { get; set; } = "";
        public string DefaultDatabase { get; set; } = "";
        public string SslMode { get; set; } = "Preferred";
        public string MySqlBinDirectory { get; set; } = "";
        public int CommandTimeoutSeconds { get; set; } = 60;
        public bool IsDefault { get; set; }
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public string DisplayAddress => $"{Username}@{Host}:{Port}";

        public string BuildConnectionString(string overrideDatabase = null)
        {
            var b = new MySqlConnectionStringBuilder
            {
                Server = string.IsNullOrWhiteSpace(Host) ? "localhost" : Host.Trim(),
                Port = Port == 0 ? 3306 : Port,
                UserID = Username ?? "",
                Password = Password ?? "",
                AllowZeroDateTime = true,
                ConvertZeroDateTime = false,
                DefaultCommandTimeout = (uint)Math.Max(5, CommandTimeoutSeconds),
                AllowUserVariables = true,
                // Show and edit values exactly as MySQL stores them (TINYINT(1) as 0/1, CHAR(36) as text).
                TreatTinyAsBoolean = false,
                GuidFormat = MySqlGuidFormat.None,
            };

            string db = !string.IsNullOrWhiteSpace(overrideDatabase) ? overrideDatabase : DefaultDatabase;
            if (!string.IsNullOrWhiteSpace(db))
                b.Database = db.Trim();

            if (Enum.TryParse<MySqlSslMode>(SslMode, true, out var parsedSsl))
                b.SslMode = parsedSsl;
            else
                b.SslMode = MySqlSslMode.Preferred;

            return b.ConnectionString;
        }
    }
}
