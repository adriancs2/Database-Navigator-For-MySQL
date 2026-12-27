namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obForeignKeyDef
    {
        public string ConstraintName { get; set; } = "";
        public string ColumnName { get; set; } = "";
        public string ReferencedSchema { get; set; } = "";
        public string ReferencedTable { get; set; } = "";
        public string ReferencedColumn { get; set; } = "";
        public string UpdateRule { get; set; } = "";
        public string DeleteRule { get; set; } = "";
    }
}
