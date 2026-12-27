namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obColumnDef
    {
        public string Name { get; set; } = "";
        public string ColumnType { get; set; } = "";
        public string DataType { get; set; } = "";
        public bool NotNull { get; set; }
        public bool AutoInc { get; set; }
        public bool Unsigned { get; set; }
        public bool Zerofill { get; set; }
        public bool Binary { get; set; }
        public bool IsPrimaryKey { get; set; }
        public string DefaultValue { get; set; }
        public string Extra { get; set; } = "";
        public string Comment { get; set; } = "";
    }
}
