using System;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class CatalogsPageApi
    {
        public static void HandleRequest()
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.WriteError("No active MySQL connection.", 400);
                return;
            }

            string action = ApiHelper.Param("action").Trim().ToLowerInvariant();
            string schema = ApiHelper.Param("schema").Trim();
            string table = ApiHelper.Param("table").Trim();

            try
            {
                switch (action)
                {
                    case "create-schema":
                        if (string.IsNullOrWhiteSpace(schema))
                        {
                            ApiHelper.WriteError("Schema name is required.");
                            return;
                        }
                        string createSql = $"CREATE DATABASE `{MySqlService.EscapeIdentifier(schema)}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci";
                        string errCreate = MySqlService.ExecuteNonQuery(active, null, createSql, out _);
                        if (errCreate != null) { ApiHelper.WriteError(errCreate); return; }
                        ApiHelper.WriteSuccess($"Schema '{schema}' created.");
                        break;

                    case "truncate-table":
                        if (string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(table))
                        {
                            ApiHelper.WriteError("Schema and table are required.");
                            return;
                        }
                        string truncSql = $"TRUNCATE TABLE `{MySqlService.EscapeIdentifier(schema)}`.`{MySqlService.EscapeIdentifier(table)}`";
                        string errTrunc = MySqlService.ExecuteNonQuery(active, schema, truncSql, out _);
                        if (errTrunc != null) { ApiHelper.WriteError(errTrunc); return; }
                        ApiHelper.WriteSuccess($"Table '{table}' truncated.");
                        break;

                    case "drop-table":
                        if (string.IsNullOrWhiteSpace(schema) || string.IsNullOrWhiteSpace(table))
                        {
                            ApiHelper.WriteError("Schema and table are required.");
                            return;
                        }
                        string dropSql = $"DROP TABLE `{MySqlService.EscapeIdentifier(schema)}`.`{MySqlService.EscapeIdentifier(table)}`";
                        string errDrop = MySqlService.ExecuteNonQuery(active, schema, dropSql, out _);
                        if (errDrop != null) { ApiHelper.WriteError(errDrop); return; }
                        ApiHelper.WriteSuccess($"Table '{table}' dropped.");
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
    }
}
