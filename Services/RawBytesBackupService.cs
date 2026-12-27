using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Security;
using System.Security.Cryptography;
using System.Threading;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using MySqlBackup.RawBytes;
using MySqlConnector;
using RawConnection = MySqlBackup.RawBytes.MySqlConnection;

namespace DatabaseNavigatorForMySQL.Services
{
    /// <summary>
    /// Backup through the managed MySqlBackup.NET.RawBytes library (lib\MySqlBackup.RawBytes.dll).
    /// Needs no mysqldump.exe.
    /// </summary>
    public static class RawBytesBackupService
    {
        private const int MB = 1024 * 1024;

        // A row must fit in one INSERT. Start small so dumps restore anywhere; grow only for very large rows.
        private static readonly int[] InsertLimits = { 1 * MB, 16 * MB, 256 * MB };

        public static MySqlCliService.CliResult RunBackup(
            obConnectionProfile profile,
            string database,
            List<string> tables, // empty = whole schema
            string outputFile,
            bool singleTransaction,
            bool addDropTable,
            bool noData,
            bool noCreateInfo,
            bool routines,
            bool triggers,
            CancellationToken ct,
            int idleTimeoutSeconds = 600)
        {
            // Written beside the target and moved on success, so a failure never destroys an earlier backup.
            string fullPath = Path.GetFullPath(outputFile);
            string tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".partial";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                ConnectionOptions connection = BuildConnectionOptions(profile, idleTimeoutSeconds);

                int limit = 0;
                for (int i = 0; i < InsertLimits.Length; i++)
                {
                    limit = InsertLimits[i];
                    var options = new BackupOptions
                    {
                        Tables = tables == null || tables.Count == 0 ? null : tables,
                        Schema = !noCreateInfo,
                        Data = !noData,
                        DropExisting = addDropTable,
                        Routines = routines,
                        Triggers = triggers,
                        Events = false, // same content as the mysqldump engine, which does not pass --events
                        MaxInsertBytes = limit,
                        Consistency = singleTransaction ? BackupConsistency.InnoDbSnapshot : BackupConsistency.None
                    };
                    try
                    {
                        Export(connection, database, tempPath, options, ct);
                        break;
                    }
                    catch (InvalidDataException) when (i < InsertLimits.Length - 1)
                    {
                        // Usually a row larger than the limit. Any other cause fails again and is reported then.
                    }
                }

                FrameworkCompat.MoveReplace(tempPath, fullPath);
                string summary = $"Backup completed: {fullPath} ({MySqlCliService.FormatBytes(new FileInfo(fullPath).Length)})";
                if (limit > InsertLimits[0])
                    summary += $"\nThis schema has very large rows: INSERT statements are up to {limit / MB} MB, so the restore server's max_allowed_packet must be larger than that.";
                return new MySqlCliService.CliResult { Success = true, Summary = summary };
            }
            catch (Exception ex)
            {
                string message = ct.IsCancellationRequested
                    ? "Stopped because the application is closing."
                    : "MySqlBackup.NET.RawBytes failed: " + ex.Message;
                return new MySqlCliService.CliResult { Success = false, Summary = message };
            }
            finally
            {
                try { File.Delete(tempPath); } catch { }
            }
        }

        private static void Export(ConnectionOptions connection, string database, string path, BackupOptions options, CancellationToken ct)
        {
            using (var conn = RawConnection.Open(connection))
            // The library checks the token between packets; closing the socket also ends a blocked read.
            using (ct.Register(() => { try { conn.Dispose(); } catch { } }))
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
                new BackupEngine(conn).Export(database, file, options, ct);
        }

        /// <summary>
        /// Maps the profile's SSL mode. The library only accepts an OS-trusted or a pinned certificate, while
        /// Preferred / Required accept any certificate (MySQL's own is self-signed). So connect once with
        /// MySqlConnector under the profile's rules, then pin the certificate it accepted.
        /// </summary>
        private static ConnectionOptions BuildConnectionOptions(obConnectionProfile profile, int timeoutSeconds)
        {
            var b = new MySqlConnectionStringBuilder(profile.BuildConnectionString()) { Pooling = false };
            string certificateSha256 = null;

            using (var probe = new MySqlConnector.MySqlConnection(b.ConnectionString))
            {
                if (b.SslMode != MySqlSslMode.None)
                {
                    probe.RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                    {
                        if (certificate == null) return false;
                        if (b.SslMode == MySqlSslMode.VerifyFull && errors != SslPolicyErrors.None) return false;
                        if (b.SslMode == MySqlSslMode.VerifyCA && (errors & ~SslPolicyErrors.RemoteCertificateNameMismatch) != 0) return false;
                        using (var sha = SHA256.Create())
                            certificateSha256 = FrameworkCompat.ToHex(sha.ComputeHash(certificate.GetRawCertData()));
                        return true;
                    };
                }
                probe.Open();
            }

            return new ConnectionOptions
            {
                Host = b.Server,
                Port = (int)b.Port,
                User = b.UserID,
                Password = b.Password,
                UseTls = certificateSha256 != null, // null: SSL off, or Preferred on a server without TLS
                ServerCertificateSha256 = certificateSha256,
                TimeoutSeconds = timeoutSeconds
            };
        }
    }
}
