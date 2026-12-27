namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obIndexRow
    {
        public string TableName { get; set; } = "";
        public string IndexName { get; set; } = "";
        public bool NonUnique { get; set; }
        public string Columns { get; set; } = "";
        public string IndexType { get; set; } = "";
    }
}
