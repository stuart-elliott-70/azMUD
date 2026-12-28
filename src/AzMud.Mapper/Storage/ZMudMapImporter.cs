using System.Globalization;
using AzMud.Mapper.Model;
using Microsoft.Data.Sqlite;

namespace AzMud.Mapper.Storage;

/// <summary>What <see cref="ZMudMapImporter.Convert"/> read.</summary>
public sealed record ZMudMapImportResult(int Rooms, int Exits, int Zones);

/// <summary>
/// Converts a zMUD 7 or cMUD 2 map (<c>*.mdb</c>, a Jet 4 database) to a cMUD 3 map (<c>*.dbm</c>). Both have the same 14
/// tables with the same columns (docs/formats/cmud-map-dbm.md §14.3), so every row is copied with its ids.
/// </summary>
public static class ZMudMapImporter
{
    /// <summary>True when the file is a Jet database (whatever its extension).</summary>
    public static bool IsZMudMap(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> head = stackalloc byte[32];
            return stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && JetDatabase.IsJet(head);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Writes the map <paramref name="mdbPath"/> as <paramref name="dbmPath"/>, which must not exist. The original is only read.</summary>
    /// <exception cref="InvalidDataException">The file is not a zMUD map, or is damaged or in an older Access format.</exception>
    public static ZMudMapImportResult Convert(string mdbPath, string dbmPath)
    {
        if (File.Exists(dbmPath)) throw new IOException($"{dbmPath} already exists.");
        var source = JetDatabase.Open(mdbPath);
        foreach (var table in new[] { "ObjectTbl", "ExitTbl", "ZoneTbl" })
            if (!source.Tables.ContainsKey(table)) throw new InvalidDataException($"{Path.GetFileName(mdbPath)} is an Access database, but not a zMUD map (it has no {table}).");

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            CmudMapStore.CreateFile(dbmPath);
            using var conn = CmudMapStore.Open(dbmPath, SqliteOpenMode.ReadWrite);
            using var tx = conn.BeginTransaction();
            foreach (var table in CmudSchema.TableDdl.Keys)
                if (source.Tables.ContainsKey(table)) counts[table] = CopyTable(source, table, conn, tx);
            tx.Commit();
        }
        catch
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbmPath)) File.Delete(dbmPath);
            throw;
        }
        return new ZMudMapImportResult(counts["ObjectTbl"], counts["ExitTbl"], counts["ZoneTbl"]);
    }

    private static int CopyTable(JetDatabase source, string table, SqliteConnection conn, SqliteTransaction tx)
    {
        var (columns, rows) = source.ReadTable(table);
        // An empty table keeps the rows a new map has (the default room and link kinds).
        if (rows.Count == 0) return 0;
        using (var clear = conn.CreateCommand())
        {
            clear.Transaction = tx;
            clear.CommandText = $"DELETE FROM [{table}]";
            clear.ExecuteNonQuery();
        }
        var known = CmudMapStore.TableColumns(conn, table, tx);
        var copied = Enumerable.Range(0, columns.Count).Where(i => known.Contains(columns[i].Name)).ToArray();
        using var insert = conn.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = $"INSERT INTO [{table}] ({string.Join(",", copied.Select(i => $"[{columns[i].Name}]"))}) VALUES (" +
            string.Join(",", copied.Select(i => columns[i].Type is JetType.Text or JetType.Memo or JetType.DateTime ? $"CAST(@p{i} AS TEXT)" : $"@p{i}")) + ")";
        foreach (var i in copied) insert.Parameters.Add(new SqliteParameter("@p" + i, null));
        foreach (var row in rows)
        {
            for (var n = 0; n < copied.Length; n++)
                insert.Parameters[n].Value = row[copied[n]] switch
                {
                    null => DBNull.Value,
                    bool b => b ? "Y" : "N",
                    string s => MapText.Encode(s, MapTextEncoding.Ansi),
                    DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    var value => value,
                };
            insert.ExecuteNonQuery();
        }
        return rows.Count;
    }
}
