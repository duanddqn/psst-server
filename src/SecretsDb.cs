using Microsoft.Data.Sqlite;

namespace PsstServer;

sealed class SecretsDb : IDisposable
{
    private readonly SqliteConnection _conn;

    public SecretsDb(string dbPath)
    {
        _conn = new SqliteConnection($"Data Source={dbPath}");
        _conn.Open();
        Migrate();
    }

    private void Migrate()
    {
        Exec("""
            CREATE TABLE IF NOT EXISTS vaults (
                name       TEXT PRIMARY KEY,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS secrets (
                vault      TEXT NOT NULL DEFAULT 'default',
                name       TEXT NOT NULL,
                value      TEXT NOT NULL,
                tags       TEXT NOT NULL DEFAULT '[]',
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                PRIMARY KEY (vault, name)
            );
            CREATE TABLE IF NOT EXISTS history (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                vault       TEXT NOT NULL DEFAULT 'default',
                name        TEXT NOT NULL,
                value       TEXT NOT NULL,
                tags        TEXT NOT NULL DEFAULT '[]',
                archived_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_history_vault_name ON history(vault, name);
            """);

        // Ensure default vault exists
        Exec("INSERT OR IGNORE INTO vaults (name, created_at) VALUES ('default', datetime('now'))");
    }

    private void Exec(string sql)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    // --- Vault management ---

    public List<VaultRecord> ListVaults()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT name, created_at FROM vaults WHERE name != 'default' ORDER BY name";
        using var r = cmd.ExecuteReader();
        var results = new List<VaultRecord>();
        while (r.Read()) results.Add(new VaultRecord(r.GetString(0), r.GetString(1)));
        return results;
    }

    public bool CreateVault(string vault)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO vaults (name, created_at) VALUES ($name, $now)";
        cmd.Parameters.AddWithValue("$name", vault);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool DeleteVault(string vault)
    {
        if (vault == "default") return false; // protect default vault
        using var tx = _conn.BeginTransaction();

        void RunInTx(string sql, string v)
        {
            using var c = _conn.CreateCommand();
            c.Transaction = tx;
            c.CommandText = sql;
            c.Parameters.AddWithValue("$vault", v);
            c.ExecuteNonQuery();
        }

        RunInTx("DELETE FROM history WHERE vault = $vault", vault);
        RunInTx("DELETE FROM secrets WHERE vault = $vault", vault);
        RunInTx("DELETE FROM vaults WHERE name = $vault", vault);
        tx.Commit();
        return true;
    }

    // --- Secret operations (vault-namespaced) ---

    public SecretRecord? Get(string vault, string name)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT name, value, tags, created_at, updated_at FROM secrets WHERE vault = $vault AND name = $name";
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new SecretRecord(r.GetString(0), r.GetString(1), ParseTags(r.GetString(2)), r.GetString(3), r.GetString(4));
    }

    public List<SecretMetaRecord> List(string vault, IReadOnlyList<string>? filterTags = null)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT name, tags, created_at, updated_at FROM secrets WHERE vault = $vault ORDER BY name";
        cmd.Parameters.AddWithValue("$vault", vault);
        using var r = cmd.ExecuteReader();
        var results = new List<SecretMetaRecord>();
        while (r.Read())
        {
            var tags = ParseTags(r.GetString(1));
            if (filterTags is { Count: > 0 } && !filterTags.Any(t => tags.Contains(t)))
                continue;
            results.Add(new SecretMetaRecord(r.GetString(0), tags, r.GetString(2), r.GetString(3)));
        }
        return results;
    }

    public void Set(string vault, string name, string value, List<string> tags)
    {
        var now = DateTime.UtcNow.ToString("o");
        var existing = Get(vault, name);

        using var tx = _conn.BeginTransaction();

        if (existing is not null)
        {
            using var archiveCmd = _conn.CreateCommand();
            archiveCmd.Transaction = tx;
            archiveCmd.CommandText = """
                INSERT INTO history (vault, name, value, tags, archived_at)
                VALUES ($vault, $name, $value, $tags, $now)
                """;
            archiveCmd.Parameters.AddWithValue("$vault", vault);
            archiveCmd.Parameters.AddWithValue("$name", name);
            archiveCmd.Parameters.AddWithValue("$value", existing.Value);
            archiveCmd.Parameters.AddWithValue("$tags", SerializeTags(existing.Tags));
            archiveCmd.Parameters.AddWithValue("$now", now);
            archiveCmd.ExecuteNonQuery();

            using var pruneCmd = _conn.CreateCommand();
            pruneCmd.Transaction = tx;
            pruneCmd.CommandText = """
                DELETE FROM history WHERE vault = $vault AND name = $name AND id NOT IN (
                    SELECT id FROM history WHERE vault = $vault AND name = $name ORDER BY id DESC LIMIT 10
                )
                """;
            pruneCmd.Parameters.AddWithValue("$vault", vault);
            pruneCmd.Parameters.AddWithValue("$name", name);
            pruneCmd.ExecuteNonQuery();
        }

        using var upsert = _conn.CreateCommand();
        upsert.Transaction = tx;
        upsert.CommandText = """
            INSERT INTO secrets (vault, name, value, tags, created_at, updated_at)
            VALUES ($vault, $name, $value, $tags, $now, $now)
            ON CONFLICT(vault, name) DO UPDATE SET value = $value, tags = $tags, updated_at = $now
            """;
        upsert.Parameters.AddWithValue("$vault", vault);
        upsert.Parameters.AddWithValue("$name", name);
        upsert.Parameters.AddWithValue("$value", value);
        upsert.Parameters.AddWithValue("$tags", SerializeTags(tags));
        upsert.Parameters.AddWithValue("$now", now);
        upsert.ExecuteNonQuery();

        // Ensure vault is registered
        using var vaultCmd = _conn.CreateCommand();
        vaultCmd.Transaction = tx;
        vaultCmd.CommandText = "INSERT OR IGNORE INTO vaults (name, created_at) VALUES ($vault, $now)";
        vaultCmd.Parameters.AddWithValue("$vault", vault);
        vaultCmd.Parameters.AddWithValue("$now", now);
        vaultCmd.ExecuteNonQuery();

        tx.Commit();
    }

    public bool Delete(string vault, string name)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM secrets WHERE vault = $vault AND name = $name";
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool SetTags(string vault, string name, List<string> tags)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "UPDATE secrets SET tags = $tags, updated_at = $now WHERE vault = $vault AND name = $name";
        cmd.Parameters.AddWithValue("$tags", SerializeTags(tags));
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        return cmd.ExecuteNonQuery() > 0;
    }

    public List<HistoryEntryRecord> GetHistory(string vault, string name)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT id, tags, archived_at FROM history WHERE vault = $vault AND name = $name ORDER BY id ASC";
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        using var r = cmd.ExecuteReader();
        var rows = new List<(long id, string tags, string archivedAt)>();
        while (r.Read()) rows.Add((r.GetInt64(0), r.GetString(1), r.GetString(2)));

        return rows.Select((row, i) => new HistoryEntryRecord(
            i + 1,
            ParseTags(row.tags),
            row.archivedAt
        )).Reverse().ToList();
    }

    public string? GetHistoryVersion(string vault, string name, int version)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM history WHERE vault = $vault AND name = $name ORDER BY id ASC";
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        using var r = cmd.ExecuteReader();
        var rows = new List<string>();
        while (r.Read()) rows.Add(r.GetString(0));
        if (version < 1 || version > rows.Count) return null;
        return rows[version - 1];
    }

    public bool Rollback(string vault, string name, int targetVersion)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT value, tags FROM history WHERE vault = $vault AND name = $name ORDER BY id ASC";
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        using var r = cmd.ExecuteReader();
        var rows = new List<(string value, string tags)>();
        while (r.Read()) rows.Add((r.GetString(0), r.GetString(1)));
        if (targetVersion < 1 || targetVersion > rows.Count) return false;
        var (value, tags) = rows[targetVersion - 1];
        Set(vault, name, value, ParseTags(tags));
        return true;
    }

    public void ClearHistory(string vault, string name)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM history WHERE vault = $vault AND name = $name";
        cmd.Parameters.AddWithValue("$vault", vault);
        cmd.Parameters.AddWithValue("$name", name);
        cmd.ExecuteNonQuery();
    }

    private static List<string> ParseTags(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "[]") return [];
        return System.Text.Json.JsonSerializer.Deserialize(json, AppJsonContext.Default.ListString) ?? [];
    }

    private static string SerializeTags(List<string> tags) =>
        System.Text.Json.JsonSerializer.Serialize(tags, AppJsonContext.Default.ListString);

    public void Dispose() => _conn.Dispose();
}
