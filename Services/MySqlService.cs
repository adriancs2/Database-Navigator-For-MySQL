using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.engine.Models;
using MySqlConnector;

namespace DatabaseNavigatorForMySQL.Services
{
    /// <summary>
    /// Shared MySQL service providing connection testing, schema inspection, table editing,
    /// query execution, and server administration queries. HTTP-free so it can be called anywhere.
    /// </summary>
    public static class MySqlService
    {
        public static string EscapeIdentifier(string identifier)
        {
            return (identifier ?? "").Replace("`", "``").Replace("\\", "");
        }

        public static obConnectionTestResult TestConnection(obConnectionProfile profile)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                using (var conn = new MySqlConnection(profile.BuildConnectionString()))
                {
                    conn.Open();
                    string version = conn.ServerVersion ?? "";
                    string currentUser = "";
                    using (var cmd = new MySqlCommand("SELECT CURRENT_USER()", conn))
                    {
                        object u = cmd.ExecuteScalar();
                        currentUser = u?.ToString() ?? "";
                    }
                    sw.Stop();
                    return new obConnectionTestResult
                    {
                        Success = true,
                        Message = $"Connected to MySQL {version} as {currentUser} ({sw.Elapsed.TotalMilliseconds:F0} ms)",
                        ServerVersion = version,
                        CurrentUser = currentUser,
                        LatencyMs = sw.Elapsed.TotalMilliseconds
                    };
                }
            }
            catch (MySqlException ex)
            {
                sw.Stop();
                return new obConnectionTestResult
                {
                    Success = false,
                    Message = $"Connection failed: MySQL Error ({ex.Number}): {ex.Message}",
                    LatencyMs = sw.Elapsed.TotalMilliseconds
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new obConnectionTestResult
                {
                    Success = false,
                    Message = "Connection failed: " + ex.Message,
                    LatencyMs = sw.Elapsed.TotalMilliseconds
                };
            }
        }

        public static List<string> GetDatabases(obConnectionProfile profile)
        {
            var list = new List<string>();
            if (profile == null) return list;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new MySqlCommand("SHOW DATABASES", conn))
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                        list.Add(r.GetString(0));
                }
            }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static List<obTableStat> GetTablesWithStats(obConnectionProfile profile, string schema)
        {
            var list = new List<obTableStat>();
            if (profile == null || string.IsNullOrWhiteSpace(schema)) return list;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();
                const string sql = @"
SELECT TABLE_NAME,
       COALESCE(ENGINE, '') AS ENGINE,
       COALESCE(TABLE_ROWS, 0) AS TABLE_ROWS,
       COALESCE(DATA_LENGTH, 0) AS DATA_LENGTH,
       COALESCE(INDEX_LENGTH, 0) AS INDEX_LENGTH,
       UPDATE_TIME,
       COALESCE(TABLE_COLLATION, '') AS TABLE_COLLATION,
       COALESCE(TABLE_COMMENT, '') AS TABLE_COMMENT
FROM information_schema.TABLES
WHERE TABLE_SCHEMA = @schema AND TABLE_TYPE = 'BASE TABLE'
ORDER BY TABLE_NAME";

                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new obTableStat
                            {
                                TableName = r.GetString(0),
                                Engine = r.GetString(1),
                                Rows = Convert.ToInt64(r.GetValue(2)),
                                DataLength = Convert.ToInt64(r.GetValue(3)),
                                IndexLength = Convert.ToInt64(r.GetValue(4)),
                                UpdateTime = r.IsDBNull(5) ? "" : Convert.ToDateTime(r.GetValue(5)).ToString("yyyy-MM-dd HH:mm:ss"),
                                Collation = r.GetString(6),
                                Comment = r.GetString(7)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public static List<obIndexRow> GetSchemaIndices(obConnectionProfile profile, string schema, string filterTable = null)
        {
            var list = new List<obIndexRow>();
            if (profile == null || string.IsNullOrWhiteSpace(schema)) return list;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();
                string sql = @"
SELECT TABLE_NAME,
       INDEX_NAME,
       MIN(NON_UNIQUE) AS NON_UNIQUE,
       GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX SEPARATOR ', ') AS COLS,
       MAX(INDEX_TYPE) AS INDEX_TYPE
FROM information_schema.STATISTICS
WHERE TABLE_SCHEMA = @schema" +
                    (string.IsNullOrWhiteSpace(filterTable) ? "" : " AND TABLE_NAME = @tbl") + @"
GROUP BY TABLE_NAME, INDEX_NAME
ORDER BY TABLE_NAME, CASE WHEN INDEX_NAME = 'PRIMARY' THEN 0 ELSE 1 END, INDEX_NAME";

                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    if (!string.IsNullOrWhiteSpace(filterTable))
                        cmd.Parameters.AddWithValue("@tbl", filterTable);

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new obIndexRow
                            {
                                TableName = r.GetString(0),
                                IndexName = r.GetString(1),
                                NonUnique = Convert.ToInt32(r.GetValue(2)) != 0,
                                Columns = r.IsDBNull(3) ? "" : r.GetString(3),
                                IndexType = r.IsDBNull(4) ? "" : r.GetString(4)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public static List<obViewRow> GetViews(obConnectionProfile profile, string schema)
        {
            var list = new List<obViewRow>();
            if (profile == null || string.IsNullOrWhiteSpace(schema)) return list;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();
                const string sql = @"
SELECT TABLE_NAME, COALESCE(DEFINER, ''), COALESCE(SECURITY_TYPE, ''), COALESCE(IS_UPDATABLE, ''), COALESCE(VIEW_DEFINITION, '')
FROM information_schema.VIEWS
WHERE TABLE_SCHEMA = @schema
ORDER BY TABLE_NAME";

                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new obViewRow
                            {
                                ViewName = r.GetString(0),
                                Definer = r.GetString(1),
                                SecurityType = r.GetString(2),
                                IsUpdatable = r.GetString(3),
                                Definition = r.GetString(4)
                            });
                        }
                    }
                }
            }
            return list;
        }

        public static List<obRoutineRow> GetRoutines(obConnectionProfile profile, string schema)
        {
            var list = new List<obRoutineRow>();
            if (profile == null || string.IsNullOrWhiteSpace(schema)) return list;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();
                const string sql = @"
SELECT ROUTINE_NAME, COALESCE(ROUTINE_TYPE, ''), COALESCE(DEFINER, ''), CREATED, LAST_ALTERED
FROM information_schema.ROUTINES
WHERE ROUTINE_SCHEMA = @schema
ORDER BY ROUTINE_TYPE, ROUTINE_NAME";

                using (var cmd = new MySqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new obRoutineRow
                            {
                                RoutineName = r.GetString(0),
                                RoutineType = r.GetString(1),
                                Definer = r.GetString(2),
                                Created = r.IsDBNull(3) ? "" : Convert.ToDateTime(r.GetValue(3)).ToString("yyyy-MM-dd HH:mm:ss"),
                                Modified = r.IsDBNull(4) ? "" : Convert.ToDateTime(r.GetValue(4)).ToString("yyyy-MM-dd HH:mm:ss")
                            });
                        }
                    }
                }
            }
            return list;
        }

        public static obTableStructure GetTableStructure(obConnectionProfile profile, string schema, string table)
        {
            var result = new obTableStructure { Schema = schema, TableName = table };
            if (profile == null || string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(table))
                return result;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();

                // Table metadata
                using (var cmd = new MySqlCommand(@"
SELECT COALESCE(ENGINE, 'InnoDB'), COALESCE(TABLE_COLLATION, ''), COALESCE(TABLE_COMMENT, '')
FROM information_schema.TABLES
WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @tbl", conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    cmd.Parameters.AddWithValue("@tbl", table);
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            result.Engine = r.GetString(0);
                            result.Collation = r.GetString(1);
                            result.Comment = r.GetString(2);
                        }
                    }
                }

                // Columns
                using (var cmd = new MySqlCommand(@"
SELECT COLUMN_NAME, COLUMN_TYPE, DATA_TYPE, IS_NULLABLE, COLUMN_KEY, COLUMN_DEFAULT, EXTRA, COLUMN_COMMENT, COALESCE(COLLATION_NAME, '')
FROM information_schema.COLUMNS
WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @tbl
ORDER BY ORDINAL_POSITION", conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    cmd.Parameters.AddWithValue("@tbl", table);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            string colType = r.GetString(1);
                            string colTypeUpper = colType.ToUpperInvariant();
                            string extra = r.IsDBNull(6) ? "" : r.GetString(6);
                            string collation = r.IsDBNull(8) ? "" : r.GetString(8);

                            // Strip unsigned / zerofill from display datatype so flags show cleanly like MySQL Table Editor
                            string displayType = colTypeUpper
                                .Replace(" UNSIGNED", "")
                                .Replace(" ZEROFILL", "")
                                .Trim();

                            result.Columns.Add(new obColumnDef
                            {
                                Name = r.GetString(0),
                                ColumnType = displayType,
                                DataType = r.GetString(2).ToUpperInvariant(),
                                NotNull = string.Equals(r.GetString(3), "NO", StringComparison.OrdinalIgnoreCase),
                                IsPrimaryKey = string.Equals(r.GetString(4), "PRI", StringComparison.OrdinalIgnoreCase),
                                DefaultValue = r.IsDBNull(5) ? null : r.GetString(5),
                                Extra = extra,
                                AutoInc = extra.IndexOf("auto_increment", StringComparison.OrdinalIgnoreCase) >= 0,
                                Unsigned = colTypeUpper.IndexOf("UNSIGNED", StringComparison.OrdinalIgnoreCase) >= 0,
                                Zerofill = colTypeUpper.IndexOf("ZEROFILL", StringComparison.OrdinalIgnoreCase) >= 0,
                                Binary = collation.EndsWith("_bin", StringComparison.OrdinalIgnoreCase),
                                Comment = r.IsDBNull(7) ? "" : r.GetString(7)
                            });
                        }
                    }
                }

                // Foreign keys
                using (var cmd = new MySqlCommand(@"
SELECT k.CONSTRAINT_NAME, k.COLUMN_NAME, k.REFERENCED_TABLE_SCHEMA, k.REFERENCED_TABLE_NAME, k.REFERENCED_COLUMN_NAME,
       COALESCE(rc.UPDATE_RULE, ''), COALESCE(rc.DELETE_RULE, '')
FROM information_schema.KEY_COLUMN_USAGE k
LEFT JOIN information_schema.REFERENTIAL_CONSTRAINTS rc
  ON rc.CONSTRAINT_SCHEMA = k.TABLE_SCHEMA AND rc.CONSTRAINT_NAME = k.CONSTRAINT_NAME
WHERE k.TABLE_SCHEMA = @schema AND k.TABLE_NAME = @tbl AND k.REFERENCED_TABLE_NAME IS NOT NULL
ORDER BY k.CONSTRAINT_NAME, k.ORDINAL_POSITION", conn))
                {
                    cmd.Parameters.AddWithValue("@schema", schema);
                    cmd.Parameters.AddWithValue("@tbl", table);
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            result.ForeignKeys.Add(new obForeignKeyDef
                            {
                                ConstraintName = r.GetString(0),
                                ColumnName = r.GetString(1),
                                ReferencedSchema = r.GetString(2),
                                ReferencedTable = r.GetString(3),
                                ReferencedColumn = r.GetString(4),
                                UpdateRule = r.GetString(5),
                                DeleteRule = r.GetString(6)
                            });
                        }
                    }
                }

                // SHOW CREATE TABLE
                try
                {
                    string createQuery = $"SHOW CREATE TABLE `{EscapeIdentifier(schema)}`.`{EscapeIdentifier(table)}`";
                    using (var cmd = new MySqlCommand(createQuery, conn))
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read() && r.FieldCount >= 2)
                            result.CreateSql = r.GetString(1);
                    }
                }
                catch { }
            }

            result.Indices = GetSchemaIndices(profile, schema, table);
            return result;
        }

        public static obQueryResult ExecuteQuery(obConnectionProfile profile, string schema, string sql, int maxRows = 1000)
        {
            var sw = Stopwatch.StartNew();
            var res = new obQueryResult();

            if (profile == null)
            {
                res.Success = false;
                res.ErrorMessage = "No active MySQL connection configured.";
                return res;
            }

            try
            {
                using (var conn = new MySqlConnection(profile.BuildConnectionString(schema)))
                {
                    conn.Open();
                    using (var cmd = new MySqlCommand(sql, conn))
                    {
                        cmd.CommandTimeout = Math.Max(5, profile.CommandTimeoutSeconds);
                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.FieldCount > 0)
                            {
                                res.HasResultSet = true;
                                int fieldCount = reader.FieldCount;
                                for (int i = 0; i < fieldCount; i++)
                                    res.Columns.Add(reader.GetName(i));

                                int count = 0;
                                while (reader.Read())
                                {
                                    if (count >= maxRows)
                                    {
                                        res.Truncated = true;
                                        break;
                                    }

                                    var row = new List<string>(fieldCount);
                                    var nulls = new List<bool>(fieldCount);
                                    var blobs = new List<bool>(fieldCount);

                                    for (int i = 0; i < fieldCount; i++)
                                    {
                                        row.Add(FormatCell(reader, i, out bool isNull, out bool isBlob));
                                        nulls.Add(isNull);
                                        blobs.Add(isBlob);
                                    }
                                    res.Rows.Add(row);
                                    res.NullFlags.Add(nulls);
                                    res.BlobFlags.Add(blobs);
                                    count++;
                                }
                            }
                            else
                            {
                                res.HasResultSet = false;
                                res.AffectedRows = reader.RecordsAffected;
                            }
                        }
                    }
                }

                sw.Stop();
                res.Success = true;
                res.ElapsedMs = sw.Elapsed.TotalMilliseconds;

                if (res.HasResultSet && res.Columns.Count > 0)
                {
                    if (TryResolveEditableTable(profile, schema, sql, res.Columns, out string eSchema, out string eTable, out List<string> pkCols))
                    {
                        res.IsEditable = true;
                        res.EditSchema = eSchema;
                        res.EditTable = eTable;
                        res.PrimaryKeyColumns = pkCols;
                    }
                }

                return res;
            }
            catch (MySqlException ex)
            {
                sw.Stop();
                res.Success = false;
                res.ErrorMessage = $"MySQL Error ({ex.Number}): {ex.Message}";
                res.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                return res;
            }
            catch (Exception ex)
            {
                sw.Stop();
                res.Success = false;
                res.ErrorMessage = ex.Message;
                res.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                return res;
            }
        }

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>
        /// Formats a value the way the MySQL client prints it. Primary keys and edited cells are sent back
        /// as this text, so it must round-trip: no local culture, no dropped fractions, no added time part.
        /// </summary>
        private static string FormatCell(MySqlDataReader reader, int i, out bool isNull, out bool isBlob)
        {
            isBlob = false;
            isNull = reader.IsDBNull(i);
            if (isNull) return "NULL";

            string typeName = reader.GetDataTypeName(i);
            if (typeName.StartsWith("DECIMAL", StringComparison.OrdinalIgnoreCase))
                return reader.GetMySqlDecimal(i).ToString(); // DECIMAL(65) does not fit System.Decimal

            object val = reader.GetValue(i);
            switch (val)
            {
                case byte[] bytes:
                    if (TryDecodeText(bytes, out string text)) return text;
                    isBlob = true;
                    return $"[BLOB: {MySqlCliService.FormatBytes(bytes.Length)}]";

                case MySqlDateTime d:
                    string date = FormattableString.Invariant($"{d.Year:0000}-{d.Month:00}-{d.Day:00}");
                    if (string.Equals(typeName, "DATE", StringComparison.OrdinalIgnoreCase)) return date;
                    return date + FormattableString.Invariant($" {d.Hour:00}:{d.Minute:00}:{d.Second:00}") + Fraction(d.Microsecond);

                case TimeSpan ts: // MySQL TIME runs up to 838:59:59
                    var abs = ts.Duration();
                    return FormattableString.Invariant($"{(ts < TimeSpan.Zero ? "-" : "")}{(int)abs.TotalHours:00}:{abs.Minutes:00}:{abs.Seconds:00}")
                        + Fraction((int)(abs.Ticks % TimeSpan.TicksPerSecond / 10));

                default:
                    if (val is double dbl) return FrameworkCompat.ToRoundTrip(dbl);
                    if (val is float flt) return FrameworkCompat.ToRoundTrip(flt);
                    return Convert.ToString(val, CultureInfo.InvariantCulture);
            }
        }

        private static string Fraction(int microseconds)
            => microseconds == 0 ? "" : "." + microseconds.ToString("000000", CultureInfo.InvariantCulture);

        /// <summary>Binary columns that hold readable text are shown as text; anything else stays a BLOB badge.</summary>
        private static bool TryDecodeText(byte[] bytes, out string text)
        {
            text = null;
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                if (b == 127 || (b < 32 && b != 9 && b != 10 && b != 13)) return false;
            }
            try { text = StrictUtf8.GetString(bytes); return true; }
            catch (DecoderFallbackException) { return false; }
        }

        public static string ExecuteNonQuery(obConnectionProfile profile, string schema, string sql, out int affectedRows)
        {
            affectedRows = 0;
            if (profile == null) return "No active MySQL connection configured.";

            try
            {
                using (var conn = new MySqlConnection(profile.BuildConnectionString(schema)))
                {
                    conn.Open();
                    using (var cmd = new MySqlCommand(sql, conn))
                    {
                        cmd.CommandTimeout = Math.Max(5, profile.CommandTimeoutSeconds);
                        affectedRows = cmd.ExecuteNonQuery();
                    }
                }
                return null;
            }
            catch (MySqlException ex)
            {
                return $"MySQL Error ({ex.Number}): {ex.Message}";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static SortedDictionary<string, string> GetKeyValueShow(obConnectionProfile profile, string showCommand)
        {
            var map = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (profile == null) return map;

            using (var conn = new MySqlConnection(profile.BuildConnectionString()))
            {
                conn.Open();
                using (var cmd = new MySqlCommand(showCommand, conn))
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        string k = r.IsDBNull(0) ? "" : r.GetValue(0).ToString();
                        string v = r.FieldCount > 1 && !r.IsDBNull(1) ? r.GetValue(1).ToString() : "";
                        map[k] = v;
                    }
                }
            }
            return map;
        }

        public static bool TryResolveEditableTable(
            obConnectionProfile profile,
            string defaultSchema,
            string sql,
            List<string> resultColumns,
            out string editSchema,
            out string editTable,
            out List<string> pkColumns)
        {
            editSchema = "";
            editTable = "";
            pkColumns = new List<string>();

            if (profile == null || string.IsNullOrWhiteSpace(sql) || resultColumns == null || resultColumns.Count == 0)
                return false;

            string trimmed = sql.Trim();
            if (!trimmed.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                return false;

            // Do not allow inline edit on JOIN, GROUP BY, UNION, or DISTINCT queries
            if (System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"\b(JOIN|GROUP\s+BY|UNION|DISTINCT)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                return false;

            // Match FROM `schema`.`table` or FROM schema.table or FROM `table` or FROM table
            var m = System.Text.RegularExpressions.Regex.Match(
                trimmed,
                @"\bFROM\s+(?:(?:`([^`]+)`|([A-Za-z0-9_$]+))\s*\.\s*)?(?:`([^`]+)`|([A-Za-z0-9_$]+))",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (!m.Success) return false;

            string parsedSchema = !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : m.Groups[2].Value;
            string parsedTable = !string.IsNullOrEmpty(m.Groups[3].Value) ? m.Groups[3].Value : m.Groups[4].Value;

            if (string.IsNullOrWhiteSpace(parsedSchema))
                parsedSchema = !string.IsNullOrWhiteSpace(defaultSchema) ? defaultSchema : profile.DefaultDatabase;

            if (string.IsNullOrWhiteSpace(parsedSchema) || string.IsNullOrWhiteSpace(parsedTable))
                return false;

            try
            {
                using (var conn = new MySqlConnection(profile.BuildConnectionString()))
                {
                    conn.Open();
                    const string pkSql = @"
SELECT COLUMN_NAME
FROM information_schema.KEY_COLUMN_USAGE
WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @tbl AND CONSTRAINT_NAME = 'PRIMARY'
ORDER BY ORDINAL_POSITION";
                    using (var cmd = new MySqlCommand(pkSql, conn))
                    {
                        cmd.Parameters.AddWithValue("@schema", parsedSchema);
                        cmd.Parameters.AddWithValue("@tbl", parsedTable);
                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read())
                                pkColumns.Add(r.GetString(0));
                        }
                    }
                }
            }
            catch
            {
                return false;
            }

            if (pkColumns.Count == 0) return false;

            // Verify every PK column is present in the returned result set
            var colSet = new HashSet<string>(resultColumns, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pkColumns.Count; i++)
            {
                if (!colSet.Contains(pkColumns[i]))
                    return false;
            }

            editSchema = parsedSchema;
            editTable = parsedTable;
            return true;
        }

        public static string UpdateSingleCell(
            obConnectionProfile profile,
            string schema,
            string table,
            string column,
            string value,
            bool isNull,
            Dictionary<string, string> pkValues,
            out int affectedRows)
        {
            affectedRows = 0;
            if (profile == null) return "No active MySQL connection.";
            if (string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(table) || string.IsNullOrWhiteSpace(column))
                return "Missing target schema, table, or column.";
            if (pkValues == null || pkValues.Count == 0)
                return "Primary key values are required to update a cell.";

            try
            {
                var sb = new StringBuilder();
                sb.Append($"UPDATE `{EscapeIdentifier(schema)}`.`{EscapeIdentifier(table)}` SET `{EscapeIdentifier(column)}` = @newVal WHERE ");

                var pkKeys = new List<string>(pkValues.Keys);
                for (int i = 0; i < pkKeys.Count; i++)
                {
                    if (i > 0) sb.Append(" AND ");
                    sb.Append($"`{EscapeIdentifier(pkKeys[i])}` = @pk{i}");
                }
                sb.Append(" LIMIT 1");

                using (var conn = new MySqlConnection(profile.BuildConnectionString(schema)))
                {
                    conn.Open();
                    using (var cmd = new MySqlCommand(sb.ToString(), conn))
                    {
                        cmd.CommandTimeout = Math.Max(5, profile.CommandTimeoutSeconds);
                        cmd.Parameters.AddWithValue("@newVal", isNull ? (object)DBNull.Value : (object)(value ?? ""));
                        for (int i = 0; i < pkKeys.Count; i++)
                        {
                            cmd.Parameters.AddWithValue("@pk" + i, pkValues[pkKeys[i]] ?? "");
                        }
                        affectedRows = cmd.ExecuteNonQuery();
                    }
                }
                return null;
            }
            catch (MySqlException ex)
            {
                return $"MySQL Error ({ex.Number}): {ex.Message}";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }
}
