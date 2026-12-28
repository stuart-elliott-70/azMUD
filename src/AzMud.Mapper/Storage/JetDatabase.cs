using System.Buffers.Binary;
using System.Text;

namespace AzMud.Mapper.Storage;

/// <summary>A column of a <see cref="JetDatabase"/> table.</summary>
internal sealed record JetColumn(string Name, JetType Type, bool IsFixed, int Number, int VariableIndex, int FixedOffset, int Length);

/// <summary>Jet column types (the ones a zMUD map uses, and the other fixed-size ones).</summary>
internal enum JetType : byte
{
    Bool = 1,
    Byte = 2,
    Int16 = 3,
    Int32 = 4,
    Money = 5,
    Single = 6,
    Double = 7,
    DateTime = 8,
    Binary = 9,
    Text = 10,
    Ole = 11,
    Memo = 12,
    Guid = 15,
}

/// <summary>
/// A read-only reader of Microsoft Jet 4 databases (Access 2000 to 2003 <c>.mdb</c>), enough to read the tables of a zMUD
/// map without the Access driver, which 64-bit Windows does not have. It reads the table definitions, the rows (with rows
/// moved to another page) and long values, not indexes or queries.
/// </summary>
internal sealed class JetDatabase
{
    private const int PageSize = 4096;
    private const int CatalogPage = 2;

    private readonly byte[] _file;
    private readonly int _pages;

    private JetDatabase(byte[] file)
    {
        _file = file;
        _pages = file.Length / PageSize;
    }

    /// <summary>The user tables: name and definition page.</summary>
    public Dictionary<string, int> Tables { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opens a file.</summary>
    /// <exception cref="InvalidDataException">The file is not a Jet 4 database this reader understands.</exception>
    public static JetDatabase Open(string path) => Parse(File.ReadAllBytes(path));

    /// <inheritdoc cref="Open"/>
    public static JetDatabase Parse(byte[] data)
    {
        if (!IsJet(data)) throw new InvalidDataException("Not a Microsoft Access (.mdb) database.");
        if (data[0x14] == 0) throw new InvalidDataException("The database is in the Access 97 (Jet 3) format; only Access 2000 to 2003 (Jet 4) maps can be read.");
        if (data[0x14] != 1) throw new InvalidDataException("The database is in the Access 2007 or later format; only Access 2000 to 2003 (Jet 4) maps can be read.");
        if (data.Length < PageSize * 3) throw new InvalidDataException("The database file is too short.");
        var file = (byte[])data.Clone();
        Decrypt(file);
        var db = new JetDatabase(file);
        db.Guard(db.ReadCatalog);
        return db;
    }

    /// <summary>True when the bytes start like a Jet database of any version.</summary>
    public static bool IsJet(ReadOnlySpan<byte> head) =>
        head.Length > 0x15 && head[..4].SequenceEqual<byte>([0, 1, 0, 0]) && head.Slice(4, 15).SequenceEqual("Standard Jet DB"u8);

    /// <summary>The columns of a table and its rows. A value is null, bool, long, double, DateTime, string or byte[].</summary>
    /// <exception cref="InvalidDataException">There is no such table, or its pages are damaged.</exception>
    public (IReadOnlyList<JetColumn> Columns, List<object?[]> Rows) ReadTable(string name)
    {
        if (!Tables.TryGetValue(name, out var page)) throw new InvalidDataException($"The database has no table {name}.");
        (IReadOnlyList<JetColumn>, List<object?[]>) result = default;
        Guard(() => result = ReadTable(page));
        return result;
    }

    // ------------------------------------------------------------------ pages

    /// <summary>A database encoded with a key ("encrypted" in Access): each page is RC4 with the key and the page's number.</summary>
    private static void Decrypt(byte[] file)
    {
        // The part of the header with the key is itself RC4, with a fixed key.
        Rc4([0xC7, 0xDA, 0x39, 0x6B], file.AsSpan(0x18, 128));
        var key = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(0x3E));
        if (key == 0) return;
        Span<byte> pageKey = stackalloc byte[4];
        for (var page = 1; page < file.Length / PageSize; page++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(pageKey, key ^ (uint)page);
            Rc4(pageKey, file.AsSpan(page * PageSize, PageSize));
        }
    }

    private static void Rc4(ReadOnlySpan<byte> key, Span<byte> data)
    {
        Span<byte> s = stackalloc byte[256];
        for (var i = 0; i < 256; i++) s[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) & 0xFF;
            j = (j + s[i]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
            data[n] ^= s[(s[i] + s[j]) & 0xFF];
        }
    }

    private void Guard(Action read)
    {
        try
        {
            read();
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new InvalidDataException("The database file is damaged (a page points outside the file).", ex);
        }
    }

    private ReadOnlySpan<byte> Page(int number)
    {
        if (number <= 0 || number >= _pages) throw new ArgumentOutOfRangeException(nameof(number));
        return _file.AsSpan(number * PageSize, PageSize);
    }

    private static int U16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt16LittleEndian(d[at..]);

    private static int I32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt32LittleEndian(d[at..]);

    /// <summary>A row's bytes on a data page, and its flags (0x8000 deleted or reached only through a pointer, 0x4000 a pointer).</summary>
    private static ReadOnlySpan<byte> Row(ReadOnlySpan<byte> page, int row, out int flags)
    {
        var start = U16(page, 14 + row * 2);
        var end = row == 0 ? PageSize : U16(page, 14 + (row - 1) * 2) & 0x1FFF;
        flags = start & 0xE000;
        start &= 0x1FFF;
        return page[start..end];
    }

    /// <summary>The row a 4-byte pointer names: its number, then its page (3 bytes).</summary>
    private ReadOnlySpan<byte> RowAt(int pointer) => Row(Page((int)((uint)pointer >> 8)), pointer & 0xFF, out _);

    // ------------------------------------------------------------------ tables

    private void ReadCatalog()
    {
        var (columns, rows) = ReadTable(CatalogPage);
        int Column(string name) => columns.ToList().FindIndex(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        int id = Column("Id"), name = Column("Name"), type = Column("Type"), flags = Column("Flags");
        if (id < 0 || name < 0 || type < 0) throw new InvalidDataException("The database catalog cannot be read.");
        foreach (var row in rows)
            if (row[type] is 1L && row[id] is long page && row[name] is string table && (flags < 0 || ((row[flags] as long? ?? 0) & 0x80000002) == 0))
                Tables[table] = (int)page & 0xFFFFFF;
    }

    private (IReadOnlyList<JetColumn> Columns, List<object?[]> Rows) ReadTable(int definitionPage)
    {
        var definition = Definition(definitionPage);
        var columns = Columns(definition);
        var rows = new List<object?[]>(Math.Clamp(I32(definition, 16), 0, 1 << 20));
        foreach (var number in UsedPages(I32(definition, 55)))
        {
            var page = Page(number);
            if (page[0] != 1 || I32(page, 4) != definitionPage) continue;
            var count = U16(page, 12);
            for (var i = 0; i < count; i++)
            {
                var row = Row(page, i, out var flags);
                if ((flags & 0x8000) != 0) continue;
                if ((flags & 0x4000) != 0) row = RowAt(I32(row, 0));
                rows.Add(Values(row, columns));
            }
        }
        return (columns, rows);
    }

    /// <summary>A table definition: its pages joined (each continuation without its 8-byte header).</summary>
    private byte[] Definition(int number)
    {
        var bytes = new List<byte>(PageSize);
        for (var n = 0; number != 0; n++)
        {
            var page = Page(number);
            if (page[0] != 2 || n > _pages) throw new InvalidDataException("A table definition of the database is damaged.");
            bytes.AddRange(n == 0 ? page : page[8..]);
            number = I32(page, 4);
        }
        return [.. bytes];
    }

    private static List<JetColumn> Columns(ReadOnlySpan<byte> d)
    {
        var count = U16(d, 45);
        var at = 63 + I32(d, 51) * 12;
        var names = at + count * 25;
        var columns = new List<JetColumn>(count);
        for (var i = 0; i < count; i++, at += 25)
        {
            var length = U16(d, names);
            var name = Encoding.Unicode.GetString(d.Slice(names + 2, length));
            names += 2 + length;
            columns.Add(new JetColumn(name, (JetType)d[at], (d[at + 15] & 1) != 0, U16(d, at + 5), U16(d, at + 7), U16(d, at + 21), U16(d, at + 23)));
        }
        return columns;
    }

    /// <summary>The pages of a usage map: a bitmap in the row itself (type 0), or in the map pages it lists (type 1).</summary>
    private List<int> UsedPages(int pointer)
    {
        var map = RowAt(pointer);
        var pages = new List<int>();
        if (map[0] == 0) AddBits(map[5..], I32(map, 1));
        else
            for (var i = 0; 1 + i * 4 + 4 <= map.Length; i++)
                if (I32(map, 1 + i * 4) is var page and not 0) AddBits(Page(page)[4..], i * (PageSize - 4) * 8);
        return pages;

        void AddBits(ReadOnlySpan<byte> bits, int first)
        {
            for (var i = 0; i < bits.Length * 8; i++)
                if ((bits[i / 8] & 1 << (i % 8)) != 0) pages.Add(first + i);
        }
    }

    // ------------------------------------------------------------------ values

    private object?[] Values(ReadOnlySpan<byte> row, List<JetColumn> columns)
    {
        var count = U16(row, 0);
        var nulls = row.Length - (count + 7) / 8;
        var variableCount = columns.Any(c => !c.IsFixed) ? U16(row, nulls - 2) : 0;
        var values = new object?[columns.Count];
        for (var i = 0; i < values.Length; i++)
        {
            var c = columns[i];
            // A column added after the row was written is not in it.
            var set = c.Number < count && (row[nulls + c.Number / 8] & 1 << (c.Number % 8)) != 0;
            if (c.Type == JetType.Bool)
            {
                values[i] = set;
                continue;
            }
            if (!set) continue;
            if (c.IsFixed)
            {
                values[i] = Value(c.Type, row.Slice(2 + c.FixedOffset, c.Length));
                continue;
            }
            if (c.VariableIndex >= variableCount) continue;
            var start = U16(row, nulls - 4 - c.VariableIndex * 2);
            var end = U16(row, nulls - 6 - c.VariableIndex * 2);
            values[i] = Value(c.Type, row[start..end]);
        }
        return values;
    }

    private object? Value(JetType type, ReadOnlySpan<byte> d) => type switch
    {
        JetType.Byte => (long)d[0],
        JetType.Int16 => (long)BinaryPrimitives.ReadInt16LittleEndian(d),
        JetType.Int32 => (long)I32(d, 0),
        JetType.Money => BinaryPrimitives.ReadInt64LittleEndian(d) / 10000.0,
        JetType.Single => (double)BinaryPrimitives.ReadSingleLittleEndian(d),
        JetType.Double => BinaryPrimitives.ReadDoubleLittleEndian(d),
        JetType.DateTime => Date(BinaryPrimitives.ReadDoubleLittleEndian(d)),
        JetType.Text => Text(d),
        JetType.Memo => Text(LongValue(d)),
        JetType.Ole => LongValue(d),
        _ => d.ToArray(),
    };

    private static object? Date(double value)
    {
        // Days since 1899-12-30; before it, the fraction still counts forwards.
        if (value < 0) value = Math.Truncate(value) + Math.Abs(value - Math.Truncate(value));
        if (!(value is > -657434 and < 2958466)) return null;
        return new DateTime(1899, 12, 30).AddSeconds(Math.Round(value * 86400));
    }

    /// <summary>A memo or OLE value: in the row, in another row, or in a chain of rows.</summary>
    private byte[] LongValue(ReadOnlySpan<byte> d)
    {
        if (d.Length < 12) return [];
        var header = (uint)I32(d, 0);
        var length = (int)(header & 0x3FFFFFFF);
        if (length > _file.Length) throw new ArgumentOutOfRangeException(nameof(d));
        if ((header & 0x80000000) != 0) return d.Slice(12, length).ToArray();
        var pointer = I32(d, 4);
        if ((header & 0x40000000) != 0) return RowAt(pointer)[..length].ToArray();
        var bytes = new List<byte>(length);
        while (pointer != 0 && bytes.Count < length)
        {
            var part = RowAt(pointer);
            if (part.Length <= 4) break;
            bytes.AddRange(part[4..]);
            pointer = I32(part, 0);
        }
        return [.. bytes.Take(length)];
    }

    /// <summary>UTF-16 text, or "compressed" text: FF FE, then runs of single bytes and of UTF-16 with a 0 byte between them.</summary>
    private static string Text(ReadOnlySpan<byte> d)
    {
        if (d.Length < 2 || d[0] != 0xFF || d[1] != 0xFE) return Encoding.Unicode.GetString(d[..(d.Length & ~1)]);
        var sb = new StringBuilder(d.Length);
        var compressed = true;
        for (var i = 2; i < d.Length;)
        {
            if (d[i] == 0 && (compressed || i + 1 >= d.Length))
            {
                compressed = false;
                i++;
            }
            else if (compressed) sb.Append((char)d[i++]);
            else if (i + 1 < d.Length)
            {
                var c = (char)U16(d, i);
                if (c == 0) { compressed = true; i++; continue; }
                sb.Append(c);
                i += 2;
            }
            else break;
        }
        return sb.ToString();
    }
}
