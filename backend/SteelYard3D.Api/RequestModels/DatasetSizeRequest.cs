namespace SteelYard3D.Api.RequestModels;

/// <summary>仅含数据集规模的查询参数。</summary>
public class DatasetSizeRequest
{
    /// <summary>数据集规模，支持 2000 或 10000，默认 2000。</summary>
    public int DatasetSize { get; set; } = 2000;
}