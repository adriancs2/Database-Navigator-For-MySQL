use crate::config::ConnectionProfile;
use crate::mysql_cli::format_bytes;
use mysql::prelude::*;
use mysql::{Conn, OptsBuilder, Params, Row, Value};
use regex::Regex;
use serde::Serialize;
use std::collections::{BTreeMap, HashSet};
use std::time::{Duration, Instant};

#[derive(Debug, Clone, Serialize)]
pub struct TableStat {
    pub table_name: String,
    pub engine: String,
    pub rows: u64,
    pub data_length: u64,
    pub index_length: u64,
    pub update_time: String,
    pub collation: String,
    pub comment: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct IndexRow {
    pub table_name: String,
    pub index_name: String,
    pub non_unique: bool,
    pub columns: String,
    pub index_type: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct ViewRow {
    pub view_name: String,
    pub definer: String,
    pub security_type: String,
    pub is_updatable: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct RoutineRow {
    pub routine_name: String,
    pub routine_type: String,
    pub definer: String,
    pub created: String,
    pub modified: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct ColumnDef {
    pub name: String,
    pub column_type: String,
    pub data_type: String,
    pub not_null: bool,
    pub auto_inc: bool,
    pub unsigned: bool,
    pub zerofill: bool,
    pub binary: bool,
    pub is_primary_key: bool,
    pub default_value: Option<String>,
    pub comment: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct ForeignKeyDef {
    pub constraint_name: String,
    pub column_name: String,
    pub referenced_schema: String,
    pub referenced_table: String,
    pub referenced_column: String,
    pub update_rule: String,
    pub delete_rule: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct TableStructure {
    pub schema: String,
    pub table_name: String,
    pub engine: String,
    pub collation: String,
    pub comment: String,
    pub create_sql: String,
    pub columns: Vec<ColumnDef>,
    pub indices: Vec<IndexRow>,
    pub foreign_keys: Vec<ForeignKeyDef>,
}

#[derive(Debug, Clone)]
pub struct QueryResult {
    pub success: bool,
    pub error_message: String,
    pub has_result_set: bool,
    pub columns: Vec<String>,
    pub rows: Vec<Vec<String>>,
    pub null_flags: Vec<Vec<bool>>,
    pub blob_flags: Vec<Vec<bool>>,
    pub affected_rows: u64,
    pub truncated: bool,
    pub elapsed_ms: f64,
    pub is_editable: bool,
    pub edit_schema: String,
    pub edit_table: String,
    pub primary_key_columns: Vec<String>,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct ConnectionTestResult {
    pub success: bool,
    pub message: String,
    pub server_version: String,
    pub current_user: String,
    pub latency_ms: f64,
}

pub fn escape_identifier(s: &str) -> String {
    s.replace('`', "``").replace('\\', "")
}

fn build_opts(profile: &ConnectionProfile, override_db: Option<&str>) -> OptsBuilder {
    let host = if profile.host.trim().is_empty() {
        "localhost"
    } else {
        profile.host.trim()
    };
    let port = if profile.port == 0 { 3306 } else { profile.port };
    let mut b = OptsBuilder::new()
        .ip_or_hostname(Some(host))
        .tcp_port(port)
        .user(Some(profile.username.as_str()))
        .pass(if profile.password.is_empty() {
            None
        } else {
            Some(profile.password.as_str())
        })
        .tcp_connect_timeout(Some(Duration::from_secs(10)))
        .read_timeout(Some(Duration::from_secs(profile.command_timeout_seconds.max(5) as u64)));

    let db = override_db
        .filter(|s| !s.trim().is_empty())
        .or_else(|| {
            if profile.default_database.trim().is_empty() {
                None
            } else {
                Some(profile.default_database.as_str())
            }
        });
    if let Some(d) = db {
        b = b.db_name(Some(d.trim()));
    }

    b
}

fn open_conn(profile: &ConnectionProfile, override_db: Option<&str>) -> Result<Conn, String> {
    let opts = build_opts(profile, override_db);
    Conn::new(opts).map_err(|e| format!("{e}"))
}

fn val_to_cell(v: &Value) -> (String, bool, bool) {
    match v {
        Value::NULL => ("NULL".to_string(), true, false),
        Value::Bytes(b) => match std::str::from_utf8(b) {
            Ok(s) => (s.to_string(), false, false),
            Err(_) => (format!("[BLOB: {}]", format_bytes(b.len() as u64)), false, true),
        },
        Value::Int(i) => (i.to_string(), false, false),
        Value::UInt(u) => (u.to_string(), false, false),
        Value::Float(f) => (f.to_string(), false, false),
        Value::Double(d) => (d.to_string(), false, false),
        Value::Date(y, m, d, h, min, s, _) => (
            format!("{y:04}-{m:02}-{d:02} {h:02}:{min:02}:{s:02}"),
            false,
            false,
        ),
        Value::Time(neg, days, h, min, s, _) => {
            let sign = if *neg { "-" } else { "" };
            let total_h = (*days as u64) * 24 + (*h as u64);
            (format!("{sign}{total_h:02}:{min:02}:{s:02}"), false, false)
        }
    }
}

fn row_str(row: &Row, idx: usize) -> String {
    match row.as_ref(idx) {
        Some(v) => {
            let (s, is_null, _) = val_to_cell(v);
            if is_null { String::new() } else { s }
        }
        None => String::new(),
    }
}

fn row_opt_str(row: &Row, idx: usize) -> Option<String> {
    match row.as_ref(idx) {
        Some(Value::NULL) | None => None,
        Some(v) => Some(val_to_cell(v).0),
    }
}

fn row_u64(row: &Row, idx: usize) -> u64 {
    match row.as_ref(idx) {
        Some(Value::UInt(u)) => *u,
        Some(Value::Int(i)) => (*i).max(0) as u64,
        Some(Value::Bytes(b)) => std::str::from_utf8(b)
            .ok()
            .and_then(|s| s.parse::<u64>().ok())
            .unwrap_or(0),
        _ => 0,
    }
}

pub fn test_connection(profile: &ConnectionProfile) -> ConnectionTestResult {
    let start = Instant::now();
    match open_conn(profile, None) {
        Ok(mut conn) => {
            let ver_tuple = conn.server_version();
            let version = format!("{}.{}.{}", ver_tuple.0, ver_tuple.1, ver_tuple.2);
            let current_user: String = conn
                .query_first("SELECT CURRENT_USER()")
                .ok()
                .flatten()
                .unwrap_or_default();
            let ms = start.elapsed().as_secs_f64() * 1000.0;
            ConnectionTestResult {
                success: true,
                message: format!("Connected to MySQL {version} as {current_user} ({ms:.0} ms)"),
                server_version: version,
                current_user,
                latency_ms: ms,
            }
        }
        Err(e) => {
            let ms = start.elapsed().as_secs_f64() * 1000.0;
            ConnectionTestResult {
                success: false,
                message: format!("Connection failed: {e}"),
                server_version: String::new(),
                current_user: String::new(),
                latency_ms: ms,
            }
        }
    }
}

pub fn get_databases(profile: &ConnectionProfile) -> Result<Vec<String>, String> {
    let mut conn = open_conn(profile, None)?;
    let mut dbs: Vec<String> = conn
        .query("SHOW DATABASES")
        .map_err(|e| format!("{e}"))?;
    dbs.sort_by_key(|a| a.to_ascii_lowercase());
    Ok(dbs)
}

pub fn get_tables_with_stats(profile: &ConnectionProfile, schema: &str) -> Result<Vec<TableStat>, String> {
    let mut conn = open_conn(profile, None)?;
    const SQL: &str = "SELECT TABLE_NAME, COALESCE(ENGINE, ''), COALESCE(TABLE_ROWS, 0), COALESCE(DATA_LENGTH, 0), COALESCE(INDEX_LENGTH, 0), UPDATE_TIME, COALESCE(TABLE_COLLATION, ''), COALESCE(TABLE_COMMENT, '') FROM information_schema.TABLES WHERE TABLE_SCHEMA = ? AND TABLE_TYPE = 'BASE TABLE' ORDER BY TABLE_NAME";
    let rows: Vec<Row> = conn.exec(SQL, (schema,)).map_err(|e| format!("{e}"))?;
    let mut out = Vec::with_capacity(rows.len());
    for r in rows {
        out.push(TableStat {
            table_name: row_str(&r, 0),
            engine: row_str(&r, 1),
            rows: row_u64(&r, 2),
            data_length: row_u64(&r, 3),
            index_length: row_u64(&r, 4),
            update_time: row_str(&r, 5),
            collation: row_str(&r, 6),
            comment: row_str(&r, 7),
        });
    }
    Ok(out)
}

pub fn get_schema_indices(
    profile: &ConnectionProfile,
    schema: &str,
    filter_table: Option<&str>,
) -> Result<Vec<IndexRow>, String> {
    let mut conn = open_conn(profile, None)?;
    let rows: Vec<Row> = if let Some(tbl) = filter_table {
        conn.exec(
            "SELECT TABLE_NAME, INDEX_NAME, MIN(NON_UNIQUE), GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX SEPARATOR ', '), MAX(INDEX_TYPE) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = ? AND TABLE_NAME = ? GROUP BY TABLE_NAME, INDEX_NAME ORDER BY TABLE_NAME, CASE WHEN INDEX_NAME = 'PRIMARY' THEN 0 ELSE 1 END, INDEX_NAME",
            (schema, tbl),
        )
        .map_err(|e| format!("{e}"))?
    } else {
        conn.exec(
            "SELECT TABLE_NAME, INDEX_NAME, MIN(NON_UNIQUE), GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX SEPARATOR ', '), MAX(INDEX_TYPE) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = ? GROUP BY TABLE_NAME, INDEX_NAME ORDER BY TABLE_NAME, CASE WHEN INDEX_NAME = 'PRIMARY' THEN 0 ELSE 1 END, INDEX_NAME",
            (schema,),
        )
        .map_err(|e| format!("{e}"))?
    };

    let mut out = Vec::with_capacity(rows.len());
    for r in rows {
        out.push(IndexRow {
            table_name: row_str(&r, 0),
            index_name: row_str(&r, 1),
            non_unique: row_u64(&r, 2) != 0,
            columns: row_str(&r, 3),
            index_type: row_str(&r, 4),
        });
    }
    Ok(out)
}

pub fn get_views(profile: &ConnectionProfile, schema: &str) -> Result<Vec<ViewRow>, String> {
    let mut conn = open_conn(profile, None)?;
    let rows: Vec<Row> = conn
        .exec(
            "SELECT TABLE_NAME, COALESCE(DEFINER, ''), COALESCE(SECURITY_TYPE, ''), COALESCE(IS_UPDATABLE, '') FROM information_schema.VIEWS WHERE TABLE_SCHEMA = ? ORDER BY TABLE_NAME",
            (schema,),
        )
        .map_err(|e| format!("{e}"))?;
    Ok(rows
        .into_iter()
        .map(|r| ViewRow {
            view_name: row_str(&r, 0),
            definer: row_str(&r, 1),
            security_type: row_str(&r, 2),
            is_updatable: row_str(&r, 3),
        })
        .collect())
}

pub fn get_routines(profile: &ConnectionProfile, schema: &str) -> Result<Vec<RoutineRow>, String> {
    let mut conn = open_conn(profile, None)?;
    let rows: Vec<Row> = conn
        .exec(
            "SELECT ROUTINE_NAME, COALESCE(ROUTINE_TYPE, ''), COALESCE(DEFINER, ''), CREATED, LAST_ALTERED FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = ? ORDER BY ROUTINE_TYPE, ROUTINE_NAME",
            (schema,),
        )
        .map_err(|e| format!("{e}"))?;
    Ok(rows
        .into_iter()
        .map(|r| RoutineRow {
            routine_name: row_str(&r, 0),
            routine_type: row_str(&r, 1),
            definer: row_str(&r, 2),
            created: row_str(&r, 3),
            modified: row_str(&r, 4),
        })
        .collect())
}

pub fn get_table_structure(
    profile: &ConnectionProfile,
    schema: &str,
    table: &str,
) -> Result<TableStructure, String> {
    let mut conn = open_conn(profile, None)?;
    let mut ts = TableStructure {
        schema: schema.to_string(),
        table_name: table.to_string(),
        engine: "InnoDB".to_string(),
        collation: "utf8mb4_unicode_ci".to_string(),
        comment: String::new(),
        create_sql: String::new(),
        columns: Vec::new(),
        indices: Vec::new(),
        foreign_keys: Vec::new(),
    };

    if let Ok(Some(r)) = conn.exec_first::<Row, _, _>(
        "SELECT COALESCE(ENGINE, 'InnoDB'), COALESCE(TABLE_COLLATION, ''), COALESCE(TABLE_COMMENT, '') FROM information_schema.TABLES WHERE TABLE_SCHEMA = ? AND TABLE_NAME = ?",
        (schema, table),
    ) {
        ts.engine = row_str(&r, 0);
        ts.collation = row_str(&r, 1);
        ts.comment = row_str(&r, 2);
    }

    let col_rows: Vec<Row> = conn
        .exec(
            "SELECT COLUMN_NAME, COLUMN_TYPE, DATA_TYPE, IS_NULLABLE, COLUMN_KEY, COLUMN_DEFAULT, EXTRA, COLUMN_COMMENT, COALESCE(COLLATION_NAME, '') FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = ? AND TABLE_NAME = ? ORDER BY ORDINAL_POSITION",
            (schema, table),
        )
        .map_err(|e| format!("{e}"))?;

    for r in col_rows {
        let col_type = row_str(&r, 1);
        let col_type_up = col_type.to_ascii_uppercase();
        let extra = row_str(&r, 6);
        let collation = row_str(&r, 8);
        let display_type = col_type_up
            .replace(" UNSIGNED", "")
            .replace(" ZEROFILL", "")
            .trim()
            .to_string();

        ts.columns.push(ColumnDef {
            name: row_str(&r, 0),
            column_type: display_type,
            data_type: row_str(&r, 2).to_ascii_uppercase(),
            not_null: row_str(&r, 3).eq_ignore_ascii_case("NO"),
            is_primary_key: row_str(&r, 4).eq_ignore_ascii_case("PRI"),
            default_value: row_opt_str(&r, 5),
            auto_inc: extra.to_ascii_lowercase().contains("auto_increment"),
            unsigned: col_type_up.contains("UNSIGNED"),
            zerofill: col_type_up.contains("ZEROFILL"),
            binary: collation.to_ascii_lowercase().ends_with("_bin"),
            comment: row_str(&r, 7),
        });
    }

    if let Ok(fk_rows) = conn.exec::<Row, _, _>(
        "SELECT k.CONSTRAINT_NAME, k.COLUMN_NAME, k.REFERENCED_TABLE_SCHEMA, k.REFERENCED_TABLE_NAME, k.REFERENCED_COLUMN_NAME, COALESCE(rc.UPDATE_RULE, ''), COALESCE(rc.DELETE_RULE, '') FROM information_schema.KEY_COLUMN_USAGE k LEFT JOIN information_schema.REFERENTIAL_CONSTRAINTS rc ON rc.CONSTRAINT_SCHEMA = k.TABLE_SCHEMA AND rc.CONSTRAINT_NAME = k.CONSTRAINT_NAME WHERE k.TABLE_SCHEMA = ? AND k.TABLE_NAME = ? AND k.REFERENCED_TABLE_NAME IS NOT NULL ORDER BY k.CONSTRAINT_NAME, k.ORDINAL_POSITION",
        (schema, table),
    ) {
        for r in fk_rows {
            ts.foreign_keys.push(ForeignKeyDef {
                constraint_name: row_str(&r, 0),
                column_name: row_str(&r, 1),
                referenced_schema: row_str(&r, 2),
                referenced_table: row_str(&r, 3),
                referenced_column: row_str(&r, 4),
                update_rule: row_str(&r, 5),
                delete_rule: row_str(&r, 6),
            });
        }
    }

    let show_sql = format!(
        "SHOW CREATE TABLE `{}`.`{}`",
        escape_identifier(schema),
        escape_identifier(table)
    );
    if let Ok(Some(r)) = conn.query_first::<Row, _>(show_sql) {
        if r.len() >= 2 {
            ts.create_sql = row_str(&r, 1);
        }
    }

    ts.indices = get_schema_indices(profile, schema, Some(table)).unwrap_or_default();
    Ok(ts)
}

pub fn execute_query(
    profile: &ConnectionProfile,
    schema: &str,
    sql: &str,
    max_rows: usize,
) -> QueryResult {
    let start = Instant::now();
    let mut res = QueryResult {
        success: false,
        error_message: String::new(),
        has_result_set: false,
        columns: Vec::new(),
        rows: Vec::new(),
        null_flags: Vec::new(),
        blob_flags: Vec::new(),
        affected_rows: 0,
        truncated: false,
        elapsed_ms: 0.0,
        is_editable: false,
        edit_schema: String::new(),
        edit_table: String::new(),
        primary_key_columns: Vec::new(),
    };

    let mut conn = match open_conn(profile, if schema.is_empty() { None } else { Some(schema) }) {
        Ok(c) => c,
        Err(e) => {
            res.error_message = e;
            res.elapsed_ms = start.elapsed().as_secs_f64() * 1000.0;
            return res;
        }
    };

    let result_set = match conn.query_iter(sql) {
        Ok(rs) => rs,
        Err(e) => {
            res.error_message = format!("{e}");
            res.elapsed_ms = start.elapsed().as_secs_f64() * 1000.0;
            return res;
        }
    };

    let cols: Vec<String> = result_set
        .columns()
        .as_ref()
        .iter()
        .map(|c| c.name_str().into_owned())
        .collect();

    if !cols.is_empty() {
        res.has_result_set = true;
        res.columns = cols;
        let col_count = res.columns.len();

        for row_res in result_set {
            if res.rows.len() >= max_rows {
                res.truncated = true;
                break;
            }
            match row_res {
                Ok(row) => {
                    let mut vals = Vec::with_capacity(col_count);
                    let mut nulls = Vec::with_capacity(col_count);
                    let mut blobs = Vec::with_capacity(col_count);
                    for i in 0..col_count {
                        if let Some(v) = row.as_ref(i) {
                            let (s, is_n, is_b) = val_to_cell(v);
                            vals.push(s);
                            nulls.push(is_n);
                            blobs.push(is_b);
                        } else {
                            vals.push("NULL".to_string());
                            nulls.push(true);
                            blobs.push(false);
                        }
                    }
                    res.rows.push(vals);
                    res.null_flags.push(nulls);
                    res.blob_flags.push(blobs);
                }
                Err(e) => {
                    res.error_message = format!("{e}");
                    res.elapsed_ms = start.elapsed().as_secs_f64() * 1000.0;
                    return res;
                }
            }
        }
    } else {
        res.has_result_set = false;
        res.affected_rows = result_set.affected_rows();
    }

    res.success = true;
    res.elapsed_ms = start.elapsed().as_secs_f64() * 1000.0;

    if res.has_result_set && !res.columns.is_empty() {
        if let Some((e_schema, e_table, pk_cols)) =
            try_resolve_editable_table(profile, schema, sql, &res.columns)
        {
            res.is_editable = true;
            res.edit_schema = e_schema;
            res.edit_table = e_table;
            res.primary_key_columns = pk_cols;
        }
    }

    res
}

pub fn execute_non_query(
    profile: &ConnectionProfile,
    schema: Option<&str>,
    sql: &str,
) -> Result<u64, String> {
    let mut conn = open_conn(profile, schema)?;
    conn.query_drop(sql).map_err(|e| format!("{e}"))?;
    Ok(conn.affected_rows())
}

pub fn get_key_value_show(
    profile: &ConnectionProfile,
    show_cmd: &str,
) -> Result<BTreeMap<String, String>, String> {
    let mut conn = open_conn(profile, None)?;
    let rows: Vec<Row> = conn.query(show_cmd).map_err(|e| format!("{e}"))?;
    let mut map = BTreeMap::new();
    for r in rows {
        let k = row_str(&r, 0);
        let v = if r.len() > 1 { row_str(&r, 1) } else { String::new() };
        map.insert(k, v);
    }
    Ok(map)
}

fn try_resolve_editable_table(
    profile: &ConnectionProfile,
    default_schema: &str,
    sql: &str,
    result_columns: &[String],
) -> Option<(String, String, Vec<String>)> {
    let trimmed = sql.trim();
    if !trimmed.to_ascii_uppercase().starts_with("SELECT") {
        return None;
    }

    let disq = Regex::new(r"(?i)\b(JOIN|GROUP\s+BY|UNION|DISTINCT)\b").ok()?;
    if disq.is_match(trimmed) {
        return None;
    }

    let from_re = Regex::new(
        r"(?i)\bFROM\s+(?:(?:`([^`]+)`|([A-Za-z0-9_$]+))\s*\.\s*)?(?:`([^`]+)`|([A-Za-z0-9_$]+))",
    )
    .ok()?;
    let caps = from_re.captures(trimmed)?;

    let parsed_schema = caps
        .get(1)
        .or_else(|| caps.get(2))
        .map(|m| m.as_str().to_string())
        .unwrap_or_default();
    let parsed_table = caps
        .get(3)
        .or_else(|| caps.get(4))
        .map(|m| m.as_str().to_string())
        .unwrap_or_default();

    let schema = if !parsed_schema.is_empty() {
        parsed_schema
    } else if !default_schema.trim().is_empty() {
        default_schema.trim().to_string()
    } else {
        profile.default_database.trim().to_string()
    };

    if schema.is_empty() || parsed_table.is_empty() {
        return None;
    }

    let mut conn = open_conn(profile, None).ok()?;
    let pk_cols: Vec<String> = conn
        .exec(
            "SELECT COLUMN_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA = ? AND TABLE_NAME = ? AND CONSTRAINT_NAME = 'PRIMARY' ORDER BY ORDINAL_POSITION",
            (&schema, &parsed_table),
        )
        .ok()?;

    if pk_cols.is_empty() {
        return None;
    }

    let col_set: HashSet<String> = result_columns
        .iter()
        .map(|c| c.to_ascii_lowercase())
        .collect();
    for pk in &pk_cols {
        if !col_set.contains(&pk.to_ascii_lowercase()) {
            return None;
        }
    }

    Some((schema, parsed_table, pk_cols))
}

pub fn update_single_cell(
    profile: &ConnectionProfile,
    schema: &str,
    table: &str,
    column: &str,
    value: &str,
    is_null: bool,
    pk_values: &BTreeMap<String, String>,
) -> Result<u64, String> {
    if schema.trim().is_empty() || table.trim().is_empty() || column.trim().is_empty() {
        return Err("Missing target schema, table, or column.".to_string());
    }
    if pk_values.is_empty() {
        return Err("Primary key values are required to update a cell.".to_string());
    }

    let mut sql = format!(
        "UPDATE `{}`.`{}` SET `{}` = ? WHERE ",
        escape_identifier(schema),
        escape_identifier(table),
        escape_identifier(column)
    );
    let mut params: Vec<Value> = Vec::with_capacity(pk_values.len() + 1);
    if is_null {
        params.push(Value::NULL);
    } else {
        params.push(Value::Bytes(value.as_bytes().to_vec()));
    }

    for (i, (k, v)) in pk_values.iter().enumerate() {
        if i > 0 {
            sql.push_str(" AND ");
        }
        sql.push_str(&format!("`{}` = ?", escape_identifier(k)));
        params.push(Value::Bytes(v.as_bytes().to_vec()));
    }
    sql.push_str(" LIMIT 1");

    let mut conn = open_conn(profile, Some(schema))?;
    conn.exec_drop(sql, Params::Positional(params))
        .map_err(|e| format!("{e}"))?;
    Ok(conn.affected_rows())
}
