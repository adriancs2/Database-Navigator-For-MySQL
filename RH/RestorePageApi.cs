using System;
using DatabaseNavigatorForMySQL.engine;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.RH
{
    public static class RestorePageApi
    {
        public static void HandleRequest()
        {
            var active = ConnectionConfigStore.GetActive();
            if (active == null)
            {
                ApiHelper.WriteError("No active MySQL connection.");
                return;
            }

            string action = ApiHelper.Param("action").Trim().ToLowerInvariant();
            try
            {
                switch (action)
                {
                    case "browse-file":
                        string path = NativeUi.OpenFile("Open MySQL Backup File", "SQL Files (*.sql)|*.sql|All Files (*.*)|*.*");
                        ApiHelper.WriteSuccess("OK", new { path = path ?? "" });
                        break;

                    case "job-status":
                        JobTracker.WriteStatus();
                        break;

                    case "start":
                        string inputFile = ApiHelper.Param("input_file").Trim();
                        bool useOriginal = string.Equals(ApiHelper.Param("target_mode"), "original", StringComparison.OrdinalIgnoreCase);
                        string targetSchema = ApiHelper.Param("target_schema").Trim();
                        bool ignoreErrors = ApiHelper.ParamBool("ignore_errors", false);
                        bool createDb = ApiHelper.ParamBool("create_db", true);
                        string charset = ApiHelper.Param("charset", "utf8mb4").Trim();

                        if (string.IsNullOrEmpty(inputFile))
                        {
                            ApiHelper.WriteError("Please select a .sql file to restore.");
                            return;
                        }
                        if (!useOriginal && string.IsNullOrEmpty(targetSchema))
                        {
                            ApiHelper.WriteError("Please select or enter a target schema.");
                            return;
                        }

                        string jobId = JobTracker.Start(ct => MySqlCliService.RunRestore(
                            active,
                            inputFile,
                            targetSchema,
                            useOriginal,
                            createDb,
                            ignoreErrors,
                            charset,
                            ct));

                        ApiHelper.WriteSuccess("Restore started.", new { job_id = jobId });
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
