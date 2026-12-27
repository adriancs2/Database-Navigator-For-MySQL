using System.Collections.Generic;

namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obQueryResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; } = "";
        public bool HasResultSet { get; set; }
        public List<string> Columns { get; set; } = new List<string>();
        public List<List<string>> Rows { get; set; } = new List<List<string>>();
        public List<List<bool>> NullFlags { get; set; } = new List<List<bool>>();
        public List<List<bool>> BlobFlags { get; set; } = new List<List<bool>>();
        public int AffectedRows { get; set; }
        public bool Truncated { get; set; }
        public double ElapsedMs { get; set; }

        // Metadata for inline cell editing when querying a single table with primary keys
        public bool IsEditable { get; set; }
        public string EditSchema { get; set; } = "";
        public string EditTable { get; set; } = "";
        public List<string> PrimaryKeyColumns { get; set; } = new List<string>();
    }
}
