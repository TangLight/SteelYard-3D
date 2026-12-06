namespace SteelYard3D.Entity;

/// <summary>HistoryMove 移库履历记录（对应前端 MoveHistoryItemDto）。</summary>
public class MoveHistoryRecord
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
