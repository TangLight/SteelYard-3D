using System.Text;

namespace SteelYard3D.DAL;

/// <summary>
/// SQL 标识符清洗器：把配置中的库名/表名清洗为安全标识符。
/// 仅保留字母、数字与下划线，剔除 [ ] 等包装字符，避免动态拼接 SQL 时被注入。
/// </summary>
public static class SqlIdentifierSanitizer
{
    public static string Sanitize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim().Trim('[', ']').Trim();
        var builder = new StringBuilder(trimmed.Length);
        foreach (var ch in trimmed)
        {
            if (char.IsLetterOrDigit(ch) || ch == '_')
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    /// <summary>包装为 [name]（name 为空时返回 []，调用方需自行判空）。</summary>
    public static string Quote(string? raw) => "[" + Sanitize(raw) + "]";

    /// <summary>形如 [db].[dbo].[table]；db 为空时退化为 [dbo].[table]。</summary>
    public static string Qualified(string? database, string table, string schema = "dbo")
    {
        var db = Sanitize(database);
        var prefix = db.Length == 0 ? string.Empty : "[" + db + "].";
        return prefix + "[" + Sanitize(schema) + "].[" + Sanitize(table) + "]";
    }
}
