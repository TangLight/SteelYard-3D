using System.Text.Json.Serialization;

namespace SteelYard3D.Api.ResponseModels;

/// <summary>单船统计 DTO。</summary>
public class ShipSummaryDto
{
    public string ShipNo { get; set; } = string.Empty;

    public string ShipName { get; set; } = string.Empty;

    public int Count { get; set; }

    public double WeightTons { get; set; }
}

/// <summary>当日流转量 DTO。</summary>
public class TodayFlowDto
{
    public int PreStockIn { get; set; }

    public int Pretreated { get; set; }

    public int OutboundCutting { get; set; }

    public int RemnantReturn { get; set; }
}

/// <summary>
/// 五种状态计数。属性名使用 [JsonPropertyName] 固定为状态字符串原文，
/// 避免被全局 camelCase 命名策略改写（契约要求键名严格保持 PascalCase）。
/// </summary>
public class PlateStatusCounts
{
    [JsonPropertyName("PendingInspect")]
    public int PendingInspect { get; set; }

    [JsonPropertyName("InStock")]
    public int InStock { get; set; }

    [JsonPropertyName("Pretreated")]
    public int Pretreated { get; set; }

    [JsonPropertyName("ReservedWO")]
    public int ReservedWO { get; set; }

    [JsonPropertyName("Remnant")]
    public int Remnant { get; set; }
}

/// <summary>堆场 KPI DTO。</summary>
public class YardKpiDto
{
    public int DatasetSize { get; set; }

    public int TotalPlates { get; set; }

    public double TotalWeightTons { get; set; }

    public int TotalPiles { get; set; }

    public int OccupiedPiles { get; set; }

    /// <summary>垛位占用率（0~100，保留 1 位小数）。</summary>
    public double PileOccupancyRate { get; set; }

    public PlateStatusCounts ByStatus { get; set; } = new();

    public IReadOnlyList<ShipSummaryDto> ByShip { get; set; } = Array.Empty<ShipSummaryDto>();

    public TodayFlowDto TodayFlow { get; set; } = new();
}