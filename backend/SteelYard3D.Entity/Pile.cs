namespace SteelYard3D.Entity;

/// <summary>
/// 垛位实体（持久化静态几何）。
/// 演示库为每跨 16 列（X 向）× 6 行（Z 向）；SqlServer 模式由动态排布器按真实 Layout 生成。
/// </summary>
public class Pile
{
    /// <summary>垛位编号，格式 BAY-AREA-LOCATION，如 A-01-01。</summary>
    public string PileId { get; set; } = string.Empty;

    public string BayId { get; set; } = string.Empty;

    /// <summary>Layout.BAY 原始值（跨间）。</summary>
    public string Bay { get; set; } = string.Empty;

    /// <summary>Layout.Area 原始值（映射到 Z 行）。</summary>
    public string Area { get; set; } = string.Empty;

    /// <summary>Layout.Location 原始值（映射到 X 列）。</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>行号（沿 Z 方向，1..N）。</summary>
    public int Row { get; set; }

    /// <summary>列号（沿 X 方向，1..N）。</summary>
    public int Col { get; set; }

    /// <summary>垛位中心 X（米）。</summary>
    public double CenterX { get; set; }

    /// <summary>垛位中心 Z（米）。</summary>
    public double CenterZ { get; set; }

    /// <summary>最大叠放层数。</summary>
    public int MaxLayers { get; set; }

    /// <summary>当前数据集下实际叠放层数（非持久化字段，由业务层按数据集动态回填）。</summary>
    public int CurrentLayers { get; set; }

    /// <summary>Layout.Type（库存区/准备区/卸货区）。</summary>
    public string? LayoutType { get; set; }

    /// <summary>ASS_Basic.dbo.Yard.Name（厂区名称）。</summary>
    public string? YardName { get; set; }
}
