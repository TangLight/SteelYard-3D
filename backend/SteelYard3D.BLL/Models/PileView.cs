namespace SteelYard3D.BLL.Models;

/// <summary>垛位业务视图：静态几何 + 当前数据集下动态叠放层数。</summary>
public class PileView
{
    public string PileId { get; set; } = string.Empty;

    public string BayId { get; set; } = string.Empty;

    /// <summary>Layout.BAY 原始值。</summary>
    public string Bay { get; set; } = string.Empty;

    /// <summary>Layout.Area 原始值。</summary>
    public string Area { get; set; } = string.Empty;

    /// <summary>Layout.Location 原始值。</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>Layout.Type（堆位类型）。</summary>
    public string? LayoutType { get; set; }

    /// <summary>ASS_Basic.dbo.Yard.Name（厂区名称）。</summary>
    public string? YardName { get; set; }

    public int Row { get; set; }

    public int Col { get; set; }

    public double CenterX { get; set; }

    public double CenterZ { get; set; }

    public int MaxLayers { get; set; }

    public int CurrentLayers { get; set; }
}
