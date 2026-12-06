namespace SteelYard3D.Entity;

/// <summary>
/// GIS 分区静态定义（平面米制坐标，矩形范围 [MinX,MaxX] × [MinZ,MaxZ]）。
/// </summary>
public class GisZone
{
    public string ZoneId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>分区类别，取值 quayside / steel_yard / pretreatment / cutting_shop / block_shop。</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>分区体块高度（米），用于三维拉伸展示。</summary>
    public double Height { get; set; }

    /// <summary>是否可交互（仅钢板堆场可分拣交互）。</summary>
    public bool Interactive { get; set; }

    public string Description { get; set; } = string.Empty;

    public double MinX { get; set; }

    public double MaxX { get; set; }

    public double MinZ { get; set; }

    public double MaxZ { get; set; }
}