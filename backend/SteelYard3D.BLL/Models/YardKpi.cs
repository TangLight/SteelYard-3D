namespace SteelYard3D.BLL.Models;

/// <summary>堆场 KPI 汇总业务视图。</summary>
public class YardKpi
{
    public int DatasetSize { get; set; }

    public int TotalPlates { get; set; }

    public double TotalWeightTons { get; set; }

    public int TotalPiles { get; set; }

    public int OccupiedPiles { get; set; }

    /// <summary>垛位占用率（0~100，保留 1 位小数）。</summary>
    public double PileOccupancyRate { get; set; }

    /// <summary>五种状态的计数（键为状态字符串原文）。</summary>
    public IReadOnlyDictionary<string, int> ByStatus { get; set; } = new Dictionary<string, int>();

    public IReadOnlyList<ShipStat> ByShip { get; set; } = Array.Empty<ShipStat>();

    public TodayFlow TodayFlow { get; set; } = new();
}