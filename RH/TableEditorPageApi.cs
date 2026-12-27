using System;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class TableEditorPageApi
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
            string sql = ApiHelper.Param("sql").Trim();

            try
            {
                switch (action)
                {
                    case "exec-ddl":
                        if (string.IsNullOrWhiteSpace(sql))
                        {
                            ApiHelper.WriteError("SQL statement is empty.");
                            return;
                        }
                        string err = MySqlService.ExecuteNonQuery(active, schema, sql, out int affected);
                        if (err != null)
                        {
                            ApiHelper.WriteError(err);
                            return;
                        }
                        ApiHelper.WriteSuccess($"DDL executed successfully (affected rows: {affected}).");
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
