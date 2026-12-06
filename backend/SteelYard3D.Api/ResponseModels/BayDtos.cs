namespace SteelYard3D.Api.ResponseModels;

/// <summary>垛位 DTO（垛位中心坐标 + 当前叠放层数 + 原表位置字段）。</summary>
public class PileDto
{
    /// <summary>组合唯一键：BAY-AREA-LOCATION。</summary>
    public string PileId { get; set; } = string.Empty;

    /// <summary>所属跨间 ID。</summary>
    public string BayId { get; set; } = string.Empty;

    /// <summary>数据库原字段 Layout.BAY。</summary>
    public string Bay { get; set; } = string.Empty;

    /// <summary>数据库原字段 Layout.Area。</summary>
    public string Area { get; set; } = string.Empty;

    /// <summary>数据库原字段 Layout.Location。</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>数据库原字段 Layout.Type（库存区 / 准备区 / 卸货区）。</summary>
    public string? LayoutType { get; set; }

    /// <summary>关联 ASS_Basic.dbo.Yard.Name。</summary>
    public string? YardName { get; set; }

    public int Row { get; set; }

    public int Col { get; set; }

    public double CenterX { get; set; }

    public double CenterZ { get; set; }

    public int MaxLayers { get; set; }

    public int CurrentLayers { get; set; }
}

/// <summary>跨间 DTO。</summary>
public class BayDto
{
    public string BayId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>关联 ASS_Basic.dbo.Yard.Name（厂区名称）。</summary>
    public string? YardName { get; set; }

    public double OriginX { get; set; }

    public double OriginZ { get; set; }

    public double LengthX { get; set; }

    public double WidthZ { get; set; }

    public double CraneSpanZ { get; set; }

    public double CraneRailHeightY { get; set; }

    public double CraneRestX { get; set; }

    public IReadOnlyList<PileDto> Piles { get; set; } = Array.Empty<PileDto>();
}
