namespace SteelYard3D.Entity;

/// <summary>移垛写回命令。</summary>
public class MovePlateCommand
{
    /// <summary>钢板唯一号（UniqNo / PlateId）。</summary>
    public string UniqNo { get; set; } = string.Empty;

    public string ToBay { get; set; } = string.Empty;

    public string ToArea { get; set; } = string.Empty;

    public string ToLocation { get; set; } = string.Empty;

    public string? OperatorId { get; set; }

    public string? OperatorName { get; set; }

    public string? Remark { get; set; }

    public bool IsPlanMove { get; set; }

    /// <summary>目标垛位唯一键：BAY-AREA-LOCATION。</summary>
    public string ToPileId => $"{ToBay}-{ToArea}-{ToLocation}";
}
