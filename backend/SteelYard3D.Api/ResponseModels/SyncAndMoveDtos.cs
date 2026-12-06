namespace SteelYard3D.Api.ResponseModels;

/// <summary>移动履历项 DTO（对齐 frontend/src/types/yard.ts 的 MoveHistoryItemDto）。</summary>
public class MoveHistoryItemDto
{
    public string Id { get; set; } = string.Empty;

    public string UniqNo { get; set; } = string.Empty;

    public string OperateTime { get; set; } = string.Empty;

    public string MoveUser { get; set; } = string.Empty;

    public string ProgramType { get; set; } = string.Empty;

    public string FromBay { get; set; } = string.Empty;

    public string FromArea { get; set; } = string.Empty;

    public string FromLocation { get; set; } = string.Empty;

    public int FromLayer { get; set; }

    public string ToBay { get; set; } = string.Empty;

    public string ToArea { get; set; } = string.Empty;

    public string ToLocation { get; set; } = string.Empty;

    public int ToLayer { get; set; }

    public string Remark { get; set; } = string.Empty;
}

/// <summary>数据库同步版本 DTO（GET /api/yard/sync-version）。</summary>
public class SyncVersionDto
{
    /// <summary>SqlServer 或 DemoSqlite。</summary>
    public string Provider { get; set; } = string.Empty;

    public bool AllowWriteBack { get; set; }

    public int AutoSyncIntervalSeconds { get; set; }

    public string DatabaseSummary { get; set; } = string.Empty;

    /// <summary>在库张数 + 最新移动时间 + 位置层号哈希组成；入库 / 出库 / 移垛时必变。</summary>
    public string VersionToken { get; set; } = string.Empty;

    public int PlateCount { get; set; }

    public string ServerTime { get; set; } = string.Empty;
}

/// <summary>移垛结果 DTO（POST /api/plates/{plateId}/move）。</summary>
public class MovePlateResultDto
{
    public bool Success { get; set; }

    public string Message { get; set; } = string.Empty;

    public string UniqNo { get; set; } = string.Empty;

    public string FromPosition { get; set; } = string.Empty;

    public string ToPosition { get; set; } = string.Empty;

    public int ToLayer { get; set; }
}
