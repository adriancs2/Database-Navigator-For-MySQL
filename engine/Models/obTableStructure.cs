using System.Collections.Generic;

namespace DatabaseNavigatorForMySQL.engine.Models
{
    public class obTableStructure
    {
        public string Schema { get; set; } = "";
        public string TableName { get; set; } = "";
        public string Engine { get; set; } = "InnoDB";
        public string Collation { get; set; } = "utf8mb4_unicode_ci";
        public string Comment { get; set; } = "";
        public string CreateSql { get; set; } = "";
        public List<obColumnDef> Columns { get; set; } = new List<obColumnDef>();
        public List<obIndexRow> Indices { get; set; } = new List<obIndexRow>();
        public List<obForeignKeyDef> ForeignKeys { get; set; } = new List<obForeignKeyDef>();
    }
}
