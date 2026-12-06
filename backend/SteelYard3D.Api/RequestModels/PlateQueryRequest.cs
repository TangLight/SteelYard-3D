namespace SteelYard3D.Api.RequestModels;

/// <summary>钢板列表查询参数（空字符串 / 空白表示忽略该筛选条件）。</summary>
public class PlateQueryRequest
{
    /// <summary>数据集规模，支持 2000 或 10000，默认 2000。</summary>
    public int DatasetSize { get; set; } = 2000;

    public string? ShipNo { get; set; }

    public string? Grade { get; set; }

    /// <summary>三维状态（PlateStatuses 之一）。</summary>
    public string? Status { get; set; }

    /// <summary>模糊检索：UniqNo / BatchNo（钢印号）/ PatNo（材料编号）。</summary>
    public string? Keyword { get; set; }
}
