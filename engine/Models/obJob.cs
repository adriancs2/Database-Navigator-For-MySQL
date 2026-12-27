using System;

namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obJob
    {
        public bool Done { get; set; }
        public bool Success { get; set; }
        public string Message { get; set; } = "";
        public DateTime FinishedUtc { get; set; }
    }
}
