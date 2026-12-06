namespace SteelYard3D.Api.RequestModels;

/// <summary>钢板列表查询参数（空字符串表示忽略该筛选条件）。</summary>
public class PlateQueryRequest
{
    /// <summary>数据集规模，支持 2000 或 10000，默认 2000。</summary>
    public int DatasetSize { get; set; } = 2000;

    public string? ShipNo { get; set; }

    public string? Grade { get; set; }

    public string? Status { get; set; }
}