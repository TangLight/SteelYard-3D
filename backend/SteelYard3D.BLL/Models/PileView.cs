namespace SteelYard3D.BLL.Models;

/// <summary>垛位业务视图：静态几何 + 当前数据集下动态叠放层数。</summary>
public class PileView
{
    public string PileId { get; set; } = string.Empty;

    public string BayId { get; set; } = string.Empty;

    public int Row { get; set; }

    public int Col { get; set; }

    public double CenterX { get; set; }

    public double CenterZ { get; set; }

    public int MaxLayers { get; set; }

    public int CurrentLayers { get; set; }
}