namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obTableStat
    {
        public string TableName { get; set; } = "";
        public string Engine { get; set; } = "";
        public long Rows { get; set; }
        public long DataLength { get; set; }
        public long IndexLength { get; set; }
        public string UpdateTime { get; set; } = "";
        public string Collation { get; set; } = "";
        public string Comment { get; set; } = "";
    }
}
