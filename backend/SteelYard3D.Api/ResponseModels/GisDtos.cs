namespace SteelYard3D.Api.ResponseModels;

/// <summary>GeoJSON Polygon 几何（平面米制坐标）。</summary>
public class GisPolygonGeometry
{
    public string Type { get; set; } = "Polygon";

    /// <summary>[[[x, z], ...]] 外环闭合坐标。</summary>
    public double[][][] Coordinates { get; set; } = Array.Empty<double[][]>();
}

/// <summary>GIS 分区属性。</summary>
public class GisZoneProperties
{
    public string ZoneId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>分区类别：quayside / steel_yard / pretreatment / cutting_shop / block_shop。</summary>
    public string Category { get; set; } = string.Empty;

    public double Height { get; set; }

    public bool Interactive { get; set; }

    public string? Description { get; set; }
}

/// <summary>GeoJSON Feature。</summary>
public class GisZoneFeature
{
    public string Type { get; set; } = "Feature";

    public GisZoneProperties Properties { get; set; } = new();

    public GisPolygonGeometry Geometry { get; set; } = new();
}

/// <summary>GeoJSON FeatureCollection（/api/yard/gis-zones 直接返回该对象）。</summary>
public class GisFeatureCollection
{
    public string Type { get; set; } = "FeatureCollection";

    public IReadOnlyList<GisZoneFeature> Features { get; set; } = Array.Empty<GisZoneFeature>();
}