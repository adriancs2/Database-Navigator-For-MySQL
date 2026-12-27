using System;
using System.Collections.Concurrent;
using System.Threading;
using cshttp;
using DatabaseNavigatorForMySQL.engine.Models;
using DatabaseNavigatorForMySQL.Services;

namespace DatabaseNavigatorForMySQL.engine
{
    /// <summary>
    /// Runs backup / restore through WebApp.BackgroundWork so request threads return at once.
    /// The page polls "job-status" until the job is done.
    /// </summary>
    public static class JobTracker
    {
        private static readonly ConcurrentDictionary<string, obJob> _jobs = new ConcurrentDictionary<string, obJob>();

        public static string Start(Func<CancellationToken, MySqlCliService.CliResult> work)
        {
            foreach (var kv in _jobs)
            {
                if (kv.Value.Done && kv.Value.FinishedUtc < DateTime.UtcNow.AddHours(-1))
                    _jobs.TryRemove(kv.Key, out _);
            }

            string id = Guid.NewGuid().ToString("N");
            _jobs[id] = new obJob { Message = "Running..." };

            WebApp.BackgroundWork(ct =>
            {
                bool success = false;
                string message;
                try
                {
                    var res = work(ct);
                    success = res.Success;
                    message = string.IsNullOrEmpty(res.Summary) ? res.StdErr : res.Summary;
                }
                catch (Exception ex) { message = ex.Message; }

                // Replace the entry in one step so a poll never sees a half-written result.
                _jobs[id] = new obJob { Done = true, Success = success, Message = message, FinishedUtc = DateTime.UtcNow };
            });
            return id;
        }

        /// <summary>Shared "job-status" action for the backup and restore APIs.</summary>
        public static void WriteStatus()
        {
            if (!_jobs.TryGetValue(ApiHelper.Param("job_id"), out var job))
            {
                ApiHelper.WriteError("Job not found. The application may have been restarted.");
                return;
            }
            ApiHelper.WriteSuccess("OK", new { job.Done, job.Success, job.Message });
        }
    }
}
