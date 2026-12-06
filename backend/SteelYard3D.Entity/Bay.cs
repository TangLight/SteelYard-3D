namespace SteelYard3D.Entity;

/// <summary>
/// 跨间（龙门吊作业工作区）定义。
/// 坐标系约定：X = 跨间长度方向（大车方向），Z = 跨度宽度方向（小车方向），单位米。
/// </summary>
public class Bay
{
    public string BayId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>垛位编号前缀（BAY-01 对应 A，BAY-02 对应 B）。</summary>
    public string BayLetter { get; set; } = string.Empty;

    public double OriginX { get; set; }

    public double OriginZ { get; set; }

    public double LengthX { get; set; }

    public double WidthZ { get; set; }

    public double CraneSpanZ { get; set; }

    public double CraneRailHeightY { get; set; }

    public double CraneRestX { get; set; }

    /// <summary>ASS_Basic.dbo.Yard.Name（厂区名称）。</summary>
    public string? YardName { get; set; }
}
