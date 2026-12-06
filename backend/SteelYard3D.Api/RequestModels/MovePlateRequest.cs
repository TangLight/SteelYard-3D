namespace SteelYard3D.Api.RequestModels;

/// <summary>移垛请求（POST /api/plates/{plateId}/move）。</summary>
public class MovePlateRequestDto
{
    /// <summary>目标垛位唯一键 BAY-AREA-LOCATION；提供时可自动反查 toBay / toArea / toLocation。</summary>
    public string? TargetPileId { get; set; }

    public string ToBay { get; set; } = string.Empty;

    public string ToArea { get; set; } = string.Empty;

    public string ToLocation { get; set; } = string.Empty;

    public string? OperatorId { get; set; }

    public string? OperatorName { get; set; }

    public string? Remark { get; set; }

    /// <summary>是否为计划移垛（映射存储过程 @IsPlan）。</summary>
    public bool IsPlanMove { get; set; }
}
