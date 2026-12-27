namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obConnectionTestResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public string ServerVersion { get; set; } = "";
        public string CurrentUser { get; set; } = "";
        public double LatencyMs { get; set; }
    }
}
