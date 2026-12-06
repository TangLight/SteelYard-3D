namespace SteelYard3D.Api.ResponseModels;

/// <summary>钢板三维渲染项 DTO（/api/plates 列表元素）。</summary>
public class PlateRenderItemDto
{
    public string PlateId { get; set; } = string.Empty;

    public string PlateNo { get; set; } = string.Empty;

    public string ShipNo { get; set; } = string.Empty;

    public string BlockNo { get; set; } = string.Empty;

    public string Grade { get; set; } = string.Empty;

    /// <summary>状态字符串原文（PendingInspect / InStock / Pretreated / ReservedWO / Remnant）。</summary>
    public string Status { get; set; } = string.Empty;

    public string PileId { get; set; } = string.Empty;

    /// <summary>同一垛位内自下而上的层号，从 1 开始。</summary>
    public int LayerIndex { get; set; }

    public int LengthMm { get; set; }

    public int WidthMm { get; set; }

    public int ThicknessMm { get; set; }

    public double WeightTons { get; set; }

    public double PosX { get; set; }

    public double PosY { get; set; }

    public double PosZ { get; set; }
}

/// <summary>钢板详情 DTO（在渲染项基础上追加冶金/工序字段）。</summary>
public class PlateDetailDto : PlateRenderItemDto
{
    public string HeatNo { get; set; } = string.Empty;

    public string MillName { get; set; } = string.Empty;

    public string StockInTime { get; set; } = string.Empty;

    public string? PretreatTime { get; set; }

    public string? WorkOrderNo { get; set; }

    public string NextProcess { get; set; } = string.Empty;

    public string InspectionCertNo { get; set; } = string.Empty;

    public string SurfaceGrade { get; set; } = string.Empty;
}