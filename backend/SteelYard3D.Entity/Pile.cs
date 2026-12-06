namespace SteelYard3D.Entity;

/// <summary>
/// 垛位实体（SQLite 持久化静态几何）。
/// 垛位网格：每跨 16 列（X 向）× 6 行（Z 向）。
/// </summary>
public class Pile
{
    /// <summary>垛位编号，格式如 A-01-01 / B-06-16（跨间字母-行-列）。</summary>
    public string PileId { get; set; } = string.Empty;

    public string BayId { get; set; } = string.Empty;

    /// <summary>行号（沿 Z 方向，1..6）。</summary>
    public int Row { get; set; }

    /// <summary>列号（沿 X 方向，1..16）。</summary>
    public int Col { get; set; }

    /// <summary>垛位中心 X（米）。</summary>
    public double CenterX { get; set; }

    /// <summary>垛位中心 Z（米）。</summary>
    public double CenterZ { get; set; }

    /// <summary>最大叠放层数。</summary>
    public int MaxLayers { get; set; }

    /// <summary>当前数据集下实际叠放层数（非持久化字段，由业务层按 datasetSize 动态回填）。</summary>
    public int CurrentLayers { get; set; }
}