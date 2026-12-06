using Microsoft.Data.SqlClient;

namespace SteelYard3D.DAL;

/// <summary>
/// 不区分大小写的列名索引字典。
/// 以 SELECT * + SqlDataReader 读取时，先构建本字典再做列存在性判断，
/// 防止不同船厂库缺少个别扩展列（如 IsUrgentPlate / Cutting_Station）时抛异常。
/// </summary>
public sealed class SqlColumnMap
{
    private readonly Dictionary<string, int> _index;

    public SqlColumnMap(IEnumerable<string> columnNames)
    {
        _index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ordinal = 0;
        foreach (var name in columnNames)
        {
            if (!string.IsNullOrEmpty(name) && !_index.ContainsKey(name))
            {
                _index[name] = ordinal;
            }

            ordinal++;
        }
    }

    public static SqlColumnMap FromReader(SqlDataReader reader)
    {
        var names = new List<string>(reader.FieldCount);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            names.Add(reader.GetName(i));
        }

        return new SqlColumnMap(names);
    }

    public int Count => _index.Count;

    public IReadOnlyCollection<string> ColumnNames => _index.Keys;

    public bool HasColumn(string name) => _index.ContainsKey(name);

    public bool TryGetOrdinal(string name, out int ordinal) => _index.TryGetValue(name, out ordinal);

    public int this[string name] => _index[name];
}

/// <summary>基于 <see cref="SqlColumnMap"/> 的安全行读取器：缺列自动返回默认值。</summary>
public readonly struct SqlRow
{
    private readonly SqlDataReader _reader;
    private readonly SqlColumnMap _map;

    public SqlRow(SqlDataReader reader, SqlColumnMap map)
    {
        _reader = reader;
        _map = map;
    }

    public bool Has(string name) => _map.HasColumn(name);

    public string Str(string name)
    {
        if (!_map.TryGetOrdinal(name, out var ordinal) || _reader.IsDBNull(ordinal))
        {
            return string.Empty;
        }

        return Convert.ToString(_reader.GetValue(ordinal))?.Trim() ?? string.Empty;
    }

    public string? StrOrNull(string name)
    {
        var value = Str(name);
        return value.Length == 0 ? null : value;
    }

    public int Int(string name, int fallback = 0)
    {
        if (!_map.TryGetOrdinal(name, out var ordinal) || _reader.IsDBNull(ordinal))
        {
            return fallback;
        }

        return int.TryParse(Convert.ToString(_reader.GetValue(ordinal)), out var parsed) ? parsed : fallback;
    }

    public int? IntOrNull(string name)
    {
        if (!_map.TryGetOrdinal(name, out var ordinal) || _reader.IsDBNull(ordinal))
        {
            return null;
        }

        return int.TryParse(Convert.ToString(_reader.GetValue(ordinal)), out var parsed) ? parsed : null;
    }

    public double Dbl(string name, double fallback = 0)
    {
        if (!_map.TryGetOrdinal(name, out var ordinal) || _reader.IsDBNull(ordinal))
        {
            return fallback;
        }

        return double.TryParse(Convert.ToString(_reader.GetValue(ordinal)), out var parsed) ? parsed : fallback;
    }

    public bool? Bool(string name)
    {
        if (!_map.TryGetOrdinal(name, out var ordinal) || _reader.IsDBNull(ordinal))
        {
            return null;
        }

        var raw = _reader.GetValue(ordinal);
        if (raw is bool b)
        {
            return b;
        }

        var text = Convert.ToString(raw);
        if (string.Equals(text, "1", StringComparison.Ordinal) || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(text, "0", StringComparison.Ordinal) || string.Equals(text, "false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return null;
    }

    public DateTime? Date(string name)
    {
        if (!_map.TryGetOrdinal(name, out var ordinal) || _reader.IsDBNull(ordinal))
        {
            return null;
        }

        var raw = _reader.GetValue(ordinal);
        return raw is DateTime value ? value : DateTime.TryParse(Convert.ToString(raw), out var parsed) ? parsed : null;
    }
}
