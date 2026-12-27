using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using MySqlConnector;

namespace DatabaseNavigatorForMySQL.Services
{
    /// <summary>
    /// Adapted from MCP-MySQL MySqlCliService: locates mysql.exe / mysqldump.exe,
    /// writes a secure throwaway --defaults-extra-file, and runs Backup / Restore
    /// with BOM-aware UTF-8 streaming.
    /// </summary>
    public static class MySqlCliService
    {
        private static readonly string[] SearchRoots =
        {
            @"C:\Program Files\MySQL",
            @"C:\Program Files (x86)\MySQL",
            @"C:\mysql",
            @"D:\mysql",
            @"C:\xampp\mysql",
            @"C:\wamp64\bin\mysql",
            @"C:\laragon\bin\mysql",
        };

        public class CliResult
        {
            public bool Success { get; set; }
            public int ExitCode { get; set; }
            public string StdOut { get; set; } = "";
            public string StdErr { get; set; } = "";
            public bool TimedOut { get; set; }
            public string DetectedEncoding { get; set; } = "";
            public string Summary { get; set; } = "";
        }

        public static string FindBinary(string exeName, string configuredBinDir)
        {
            if (!string.IsNullOrWhiteSpace(configuredBinDir) && Directory.Exists(configuredBinDir))
            {
                string explicitPath = TryCombine(configuredBinDir, exeName);
                if (explicitPath != null) return explicitPath;
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                string found = TryCombine(dir.Trim(), exeName);
                if (found != null) return found;
            }

            foreach (string root in SearchRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string binDir in CandidateBinDirs(root))
                {
                    string found = TryCombine(binDir, exeName);
                    if (found != null) return found;
                }
            }

            return null;
        }

        private static IEnumerable<string> CandidateBinDirs(string root)
        {
            yield return root;
            yield return Path.Combine(root, "bin");
            string[] subs;
            try { subs = Directory.GetDirectories(root); }
            catch { yield break; }

            foreach (string sub in subs.OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                yield return Path.Combine(sub, "bin");
        }

        private static string TryCombine(string dir, string exe)
        {
            try
            {
                string full = Path.Combine(dir, exe);
                return File.Exists(full) ? full : null;
            }
            catch { return null; }
        }

        public static CliResult RunBackup(
            obConnectionProfile profile,
            string database,
            List<string> tables,
            string outputFile,
            bool singleTransaction,
            bool addDropTable,
            bool noData,
            bool noCreateInfo,
            bool routines,
            bool triggers,
            CancellationToken ct,
            int timeoutSeconds = 600)
        {
            string exe = FindBinary("mysqldump.exe", profile.MySqlBinDirectory);
            if (exe == null)
            {
                return new CliResult
                {
                    Success = false,
                    StdErr = "mysqldump.exe could not be located. Set the MySQL Bin Directory in Server Connections."
                };
            }

            string dir = Path.GetDirectoryName(Path.GetFullPath(outputFile));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string defaultsFile = null;
            try
            {
                defaultsFile = WriteDefaultsFile(profile);
                // One entry per argument: names and paths with spaces need no quoting.
                var args = new List<string> { "--defaults-extra-file=" + defaultsFile };
                if (singleTransaction) args.Add("--single-transaction");
                if (noData) args.Add("--no-data");
                if (noCreateInfo) args.Add("--no-create-info");
                args.Add(addDropTable ? "--add-drop-table" : "--skip-add-drop-table");
                if (routines) args.Add("--routines");
                args.Add(triggers ? "--triggers" : "--skip-triggers");
                args.Add("--default-character-set=utf8mb4");
                args.Add("--hex-blob");
                args.Add("--result-file=" + Path.GetFullPath(outputFile));
                args.Add(database);

                if (tables != null)
                {
                    for (int i = 0; i < tables.Count; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(tables[i]))
                            args.Add(tables[i].Trim());
                    }
                }

                var result = RunProcess(exe, args, timeoutSeconds, ct);
                string cleanedErr = CleanStdErr(result.StdErr);
                result.StdErr = cleanedErr;

                if (ct.IsCancellationRequested)
                {
                    result.Success = false;
                    result.Summary = "Stopped because the application is closing.";
                    return result;
                }

                if (result.TimedOut)
                {
                    result.Success = false;
                    result.Summary = $"mysqldump timed out after {timeoutSeconds}s.";
                    return result;
                }

                if (result.ExitCode != 0)
                {
                    result.Success = false;
                    result.Summary = $"mysqldump failed (exit {result.ExitCode}): {cleanedErr}";
                    return result;
                }

                var info = new FileInfo(outputFile);
                result.Success = info.Exists;
                result.Summary = info.Exists
                    ? $"Backup completed: {info.FullName} ({FormatBytes(info.Length)})"
                    : "mysqldump exited with 0 but no output file was created.";
                return result;
            }
            finally
            {
                DeleteDefaultsFile(defaultsFile);
            }
        }

        public static CliResult RunRestore(
            obConnectionProfile profile,
            string inputFile,
            string targetSchema,
            bool useOriginalSchema,
            bool createDatabase,
            bool ignoreErrors,
            string charset,
            CancellationToken ct,
            int timeoutSeconds = 1800)
        {
            if (string.IsNullOrWhiteSpace(inputFile) || !File.Exists(inputFile))
                return new CliResult { Success = false, Summary = "Backup SQL file not found." };

            string exe = FindBinary("mysql.exe", profile.MySqlBinDirectory);
            if (exe == null)
            {
                return new CliResult
                {
                    Success = false,
                    Summary = "mysql.exe could not be located. Set the MySQL Bin Directory in Server Connections."
                };
            }

            string defaultsFile = null;
            try
            {
                if (!useOriginalSchema && !string.IsNullOrWhiteSpace(targetSchema) && createDatabase)
                {
                    using (var conn = new MySqlConnection(profile.BuildConnectionString()))
                    {
                        conn.Open();
                        string safe = MySqlService.EscapeIdentifier(targetSchema);
                        using (var cmd = new MySqlCommand($"CREATE DATABASE IF NOT EXISTS `{safe}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci", conn))
                            cmd.ExecuteNonQuery();
                    }
                }

                defaultsFile = WriteDefaultsFile(profile);
                var args = new List<string> { "--defaults-extra-file=" + defaultsFile };
                args.Add("--default-character-set=" + (string.IsNullOrWhiteSpace(charset) ? "utf8mb4" : charset.Trim()));
                if (ignoreErrors) args.Add("--force");
                if (!useOriginalSchema && !string.IsNullOrWhiteSpace(targetSchema))
                    args.Add(targetSchema.Trim());

                var result = RunProcess(exe, args, timeoutSeconds, ct, inputFile);
                string cleanedErr = CleanStdErr(result.StdErr);
                result.StdErr = cleanedErr;

                if (ct.IsCancellationRequested)
                {
                    result.Success = false;
                    result.Summary = "Stopped because the application is closing.";
                    return result;
                }

                if (result.TimedOut)
                {
                    result.Success = false;
                    result.Summary = $"Restore timed out after {timeoutSeconds}s.";
                    return result;
                }

                if (result.ExitCode != 0)
                {
                    result.Success = false;
                    result.Summary = $"Restore failed (exit {result.ExitCode}): {cleanedErr}";
                    return result;
                }

                var info = new FileInfo(inputFile);
                result.Success = true;
                result.Summary = $"Restore completed ({FormatBytes(info.Length)}, {result.DetectedEncoding})" +
                    (string.IsNullOrEmpty(cleanedErr) ? "" : "\nMessages:\n" + cleanedErr);
                return result;
            }
            catch (Exception ex)
            {
                return new CliResult { Success = false, Summary = ex.Message };
            }
            finally
            {
                DeleteDefaultsFile(defaultsFile);
            }
        }

        private static string WriteDefaultsFile(obConnectionProfile profile)
        {
            string path = Path.Combine(Path.GetTempPath(), "dbnav_mysql_" + Guid.NewGuid().ToString("N") + ".cnf");
            var sb = new StringBuilder();
            sb.AppendLine("[client]");
            sb.AppendLine("host=" + (string.IsNullOrWhiteSpace(profile.Host) ? "localhost" : profile.Host.Trim()));
            sb.AppendLine("port=" + (profile.Port == 0 ? 3306 : profile.Port));
            if (!string.IsNullOrEmpty(profile.Username))
                sb.AppendLine("user=" + QuoteOptionValue(profile.Username));
            // Always written: a blank one would otherwise be filled in from the PC's global my.ini.
            sb.AppendLine("password=" + QuoteOptionValue(profile.Password ?? ""));
            // "loose-" lets clients that lack the option (MariaDB) ignore it.
            if (profile.SslMode == "Required" || profile.SslMode == "VerifyCA" || profile.SslMode == "VerifyFull")
                sb.AppendLine("loose-ssl-mode=REQUIRED");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        private static string QuoteOptionValue(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static void DeleteDefaultsFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { File.Delete(path); } catch { }
        }

        private static CliResult RunProcess(string exePath, List<string> arguments, int timeoutSeconds, CancellationToken ct, string stdinFile = null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                RedirectStandardInput = stdinFile != null,
                Arguments = FrameworkCompat.JoinArguments(arguments)
            };

            var outSb = new StringBuilder();
            var errSb = new StringBuilder();
            var result = new CliResult();

            using (var process = new Process { StartInfo = psi })
            {
                process.OutputDataReceived += (s, e) => { if (e.Data != null) outSb.AppendLine(e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) errSb.AppendLine(e.Data); };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                // App shutdown must not leave mysql.exe running behind it.
                using var stopOnShutdown = ct.Register(() => { try { process.Kill(); } catch { } });

                if (stdinFile != null)
                {
                    try
                    {
                        using (var fs = new FileStream(stdinFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var stdin = process.StandardInput.BaseStream)
                        {
                            result.DetectedEncoding = StreamSqlAsUtf8NoBom(fs, stdin);
                            stdin.Flush();
                        }
                    }
                    catch (IOException)
                    {
                        // mysql.exe may close stdin early on error
                    }
                }

                bool exited = process.WaitForExit(timeoutSeconds * 1000);
                if (exited)
                {
                    process.WaitForExit();
                    result.ExitCode = process.ExitCode;
                }
                else
                {
                    try { process.Kill(); } catch { }
                    result.TimedOut = true;
                    result.ExitCode = -1;
                }
            }

            result.StdOut = outSb.ToString();
            result.StdErr = errSb.ToString();
            return result;
        }

        private static string StreamSqlAsUtf8NoBom(FileStream fs, Stream dest)
        {
            byte[] header = new byte[4];
            int read = fs.Read(header, 0, header.Length);

            if (read >= 3 && header[0] == 0xEF && header[1] == 0xBB && header[2] == 0xBF)
            {
                fs.Position = 3;
                fs.CopyTo(dest);
                return "UTF-8 (BOM stripped)";
            }
            if (read >= 4 && header[0] == 0xFF && header[1] == 0xFE && header[2] == 0x00 && header[3] == 0x00)
            {
                fs.Position = 4;
                TranscodeStreamToUtf8(fs, new UTF32Encoding(false, false), dest);
                return "UTF-32 LE";
            }
            if (read >= 4 && header[0] == 0x00 && header[1] == 0x00 && header[2] == 0xFE && header[3] == 0xFF)
            {
                fs.Position = 4;
                TranscodeStreamToUtf8(fs, new UTF32Encoding(true, false), dest);
                return "UTF-32 BE";
            }
            if (read >= 2 && header[0] == 0xFF && header[1] == 0xFE)
            {
                fs.Position = 2;
                TranscodeStreamToUtf8(fs, new UnicodeEncoding(false, false), dest);
                return "UTF-16 LE";
            }
            if (read >= 2 && header[0] == 0xFE && header[1] == 0xFF)
            {
                fs.Position = 2;
                TranscodeStreamToUtf8(fs, new UnicodeEncoding(true, false), dest);
                return "UTF-16 BE";
            }

            fs.Position = 0;
            fs.CopyTo(dest);
            return "UTF-8";
        }

        private static void TranscodeStreamToUtf8(Stream src, Encoding srcEncoding, Stream dest)
        {
            var utf8NoBom = new UTF8Encoding(false);
            using (var reader = new StreamReader(src, srcEncoding, false, 65536, true))
            using (var writer = new StreamWriter(dest, utf8NoBom, 65536, true))
            {
                char[] buf = new char[32768];
                int n;
                while ((n = reader.Read(buf, 0, buf.Length)) > 0)
                    writer.Write(buf, 0, n);
                writer.Flush();
            }
        }

        public static string CleanStdErr(string stderr)
        {
            if (string.IsNullOrEmpty(stderr)) return "";
            var lines = stderr.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            var kept = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.IndexOf("Using a password on the command line", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                kept.Add(line);
            }
            return string.Join(Environment.NewLine, kept);
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " kB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00") + " GB";
        }
    }
}
