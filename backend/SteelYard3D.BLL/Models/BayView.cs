namespace SteelYard3D.BLL.Models;

/// <summary>跨间业务视图（含当前数据集下的垛位层数）。</summary>
public class BayView
{
    public string BayId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>ASS_Basic.dbo.Yard.Name（厂区名称）。</summary>
    public string? YardName { get; set; }

    public double OriginX { get; set; }

    public double OriginZ { get; set; }

    public double LengthX { get; set; }

    public double WidthZ { get; set; }

    public double CraneSpanZ { get; set; }

    public double CraneRailHeightY { get; set; }

    public double CraneRestX { get; set; }

    public IReadOnlyList<PileView> Piles { get; set; } = Array.Empty<PileView>();
}
