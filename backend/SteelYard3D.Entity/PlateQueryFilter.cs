namespace SteelYard3D.Entity;

/// <summary>钢板列表查询条件（空字符串/空白等价于忽略该条件）。</summary>
public class PlateQueryFilter
{
    /// <summary>演示数据集规模（2000 / 10000）；SqlServer 模式下忽略截断。</summary>
    public int DatasetSize { get; set; } = 2000;

    public string? ShipNo { get; set; }

    public string? Grade { get; set; }

    /// <summary>三维状态（PlateStatuses 之一）。</summary>
    public string? Status { get; set; }

    /// <summary>模糊检索：UniqNo / BatchNo（钢印号）/ PatNo（材料编号）。</summary>
    public string? Keyword { get; set; }

    public bool HasAnyFilter =>
        !string.IsNullOrWhiteSpace(ShipNo) ||
        !string.IsNullOrWhiteSpace(Grade) ||
        !string.IsNullOrWhiteSpace(Status) ||
        !string.IsNullOrWhiteSpace(Keyword);
}
