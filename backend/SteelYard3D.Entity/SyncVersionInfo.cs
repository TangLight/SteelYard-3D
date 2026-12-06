namespace SteelYard3D.Entity;

/// <summary>同步版本信息（对应前端 SyncVersionDto）。</summary>
public class SyncVersionInfo
{
    /// <summary>SqlServer 或 DemoSqlite。</summary>
    public string Provider { get; set; } = "DemoSqlite";

    public bool AllowWriteBack { get; set; }

    public int AutoSyncIntervalSeconds { get; set; } = 3;

    public string DatabaseSummary { get; set; } = string.Empty;

    public string VersionToken { get; set; } = string.Empty;

    public int PlateCount { get; set; }

    public string ServerTime { get; set; } = string.Empty;
}
