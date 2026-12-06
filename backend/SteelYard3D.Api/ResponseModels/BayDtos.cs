namespace SteelYard3D.Api.ResponseModels;

/// <summary>垛位 DTO（垛位中心坐标 + 当前叠放层数）。</summary>
public class PileDto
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

/// <summary>跨间 DTO。</summary>
public class BayDto
{
    public string BayId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public double OriginX { get; set; }

    public double OriginZ { get; set; }

    public double LengthX { get; set; }

    public double WidthZ { get; set; }

    public double CraneSpanZ { get; set; }

    public double CraneRailHeightY { get; set; }

    public double CraneRestX { get; set; }

    public IReadOnlyList<PileDto> Piles { get; set; } = Array.Empty<PileDto>();
}