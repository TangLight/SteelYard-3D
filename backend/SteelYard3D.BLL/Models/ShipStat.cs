namespace SteelYard3D.BLL.Models;

/// <summary>单船统计。</summary>
public class ShipStat
{
    public string ShipNo { get; set; } = string.Empty;

    public string ShipName { get; set; } = string.Empty;

    public int Count { get; set; }

    public double WeightTons { get; set; }
}