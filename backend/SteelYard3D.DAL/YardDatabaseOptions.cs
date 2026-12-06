using Microsoft.Extensions.Configuration;
using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 可配置多库数据源选项（对应 appsettings.json 的 Database 节点）。
/// 库名与连接串全部由配置决定：库名经清洗后动态拼接，SqlServer 三库支持同实例跨库或分实例独立连接。
/// </summary>
public class YardDatabaseOptions
{
    public const string DemoProvider = "DemoSqlite";

    public const string SqlServerProvider = "SqlServer";

    public string Provider { get; set; } = DemoProvider;

    /// <summary>是否允许移垛写回数据库（false 为只读安全锁）。</summary>
    public bool AllowWriteBack { get; set; } = true;

    public int AutoSyncIntervalSeconds { get; set; } = 3;

    /// <summary>是否优先调用官方存储过程 dbo.Proc_PlateMove。</summary>
    public bool UseProcPlateMove { get; set; } = true;

    /// <summary>三库连接串：SteelManagement / SteelBOM / ASSBasic。</summary>
    public Dictionary<string, string> Connections { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>三库真实库名：SteelManagement / SteelBOM / ASSBasic。</summary>
    public Dictionary<string, string> DatabaseNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool RequireIsValid { get; set; } = SteelDbDefaults.RequireIsValid;

    public List<string> ExcludedStatuses { get; } = new();

    public bool IsSqlServer => string.Equals(Provider?.Trim(), SqlServerProvider, StringComparison.OrdinalIgnoreCase);

    /// <summary>主库存库连接串。</summary>
    public string SteelManagementConnection => GetConnection(SteelDbDefaults.SteelManagement);

    /// <summary>取材物量库连接串；留空时复用主库存库连接串（同实例跨库）。</summary>
    public string SteelBomConnection => ResolveConnection(SteelDbDefaults.SteelBom);

    /// <summary>基础信息库连接串；留空时复用主库存库连接串（同实例跨库）。</summary>
    public string AssBasicConnection => ResolveConnection(SteelDbDefaults.AssBasic);

    /// <summary>清洗后的主库存库名。</summary>
    public string SteelManagementName => ResolveName(SteelDbDefaults.SteelManagement, SteelDbDefaults.SteelManagement);

    /// <summary>清洗后的取材物量库名。</summary>
    public string SteelBomName => ResolveName(SteelDbDefaults.SteelBom, SteelDbDefaults.SteelBom);

    /// <summary>清洗后的基础信息库名。</summary>
    public string AssBasicName => ResolveName(SteelDbDefaults.AssBasic, SteelDbDefaults.AssBasic);

    /// <summary>是否复用主库连接串（用于同实例跨库前 sys.databases 探测）。</summary>
    public bool SteelBomSharesManagementConnection =>
        string.IsNullOrWhiteSpace(GetConnection(SteelDbDefaults.SteelBom));

    public bool AssBasicSharesManagementConnection =>
        string.IsNullOrWhiteSpace(GetConnection(SteelDbDefaults.AssBasic));

    public string DatabaseSummary =>
        Provider + " | " + SteelManagementName + "/" + SteelBomName + "/" + AssBasicName;

    private string GetConnection(string key) =>
        Connections.TryGetValue(key, out var value) ? (value ?? string.Empty).Trim() : string.Empty;

    private string ResolveConnection(string key)
    {
        var own = GetConnection(key);
        return own.Length > 0 ? own : SteelManagementConnection;
    }

    private string ResolveName(string key, string fallback)
    {
        var raw = DatabaseNames.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
        var clean = SqlIdentifierSanitizer.Sanitize(raw);
        return clean.Length > 0 ? clean : fallback;
    }

    /// <summary>从 IConfiguration 手工绑定（不引入 Configuration.Binder 依赖）。</summary>
    public static YardDatabaseOptions FromConfiguration(IConfiguration? configuration)
    {
        var options = new YardDatabaseOptions();
        var section = configuration?.GetSection("Database");
        if (section is null || !section.Exists())
        {
            options.ExcludedStatuses.AddRange(SteelDbDefaults.ExcludedStatuses);
            return options;
        }

        options.Provider = string.IsNullOrWhiteSpace(section["Provider"]) ? options.Provider : section["Provider"]!.Trim();
        options.AllowWriteBack = ParseBool(section["AllowWriteBack"], options.AllowWriteBack);
        options.UseProcPlateMove = ParseBool(section["UseProcPlateMove"], options.UseProcPlateMove);
        options.AutoSyncIntervalSeconds = Math.Max(1, ParseInt(section["AutoSyncIntervalSeconds"], options.AutoSyncIntervalSeconds));

        foreach (var child in section.GetSection("Connections").GetChildren())
        {
            options.Connections[child.Key] = (child.Value ?? string.Empty).Trim();
        }

        foreach (var child in section.GetSection("DatabaseNames").GetChildren())
        {
            options.DatabaseNames[child.Key] = (child.Value ?? string.Empty).Trim();
        }

        var filters = section.GetSection("Filters");
        options.RequireIsValid = ParseBool(filters["RequireIsValid"], options.RequireIsValid);

        var excluded = new List<string>();
        foreach (var child in filters.GetSection("ExcludedStatuses").GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(child.Value))
            {
                excluded.Add(child.Value!.Trim());
            }
        }

        if (excluded.Count == 0)
        {
            excluded.AddRange(SteelDbDefaults.ExcludedStatuses);
        }

        options.ExcludedStatuses.AddRange(excluded);
        return options;
    }

    private static bool ParseBool(string? raw, bool fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        return bool.TryParse(raw.Trim(), out var parsed) ? parsed : fallback;
    }

    private static int ParseInt(string? raw, int fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        return int.TryParse(raw.Trim(), out var parsed) ? parsed : fallback;
    }
}
