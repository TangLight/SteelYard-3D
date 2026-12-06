namespace SteelYard3D.Entity;

/// <summary>
/// 钢板实体。
/// 同时承载三维渲染契约字段（PlateRenderItemDto）与详情契约字段（PlateDetailDto），
/// 由 API 层负责裁剪为对应 DTO。
/// </summary>
public class Plate
{
    /// <summary>确定性生成序号 1..10000（datasetSize=2000 时取前 2000 张）。</summary>
    public int Seq { get; set; }

    public string PlateId { get; set; } = string.Empty;

    public string PlateNo { get; set; } = string.Empty;

    public string ShipNo { get; set; } = string.Empty;

    public string BlockNo { get; set; } = string.Empty;

    public string Grade { get; set; } = string.Empty;

    /// <summary>状态字符串，取值见 <see cref="PlateStatuses"/>。</summary>
    public string Status { get; set; } = string.Empty;

    public string PileId { get; set; } = string.Empty;

    /// <summary>同一垛位内自下而上的层号，从 1 开始。</summary>
    public int LayerIndex { get; set; }

    public int LengthMm { get; set; }

    public int WidthMm { get; set; }

    public int ThicknessMm { get; set; }

    /// <summary>理论重量（吨）：长m × 宽m × 厚m × 7.85，保留 3 位小数。</summary>
    public double WeightTons { get; set; }

    /// <summary>垛位中心 X（米）。</summary>
    public double PosX { get; set; }

    /// <summary>钢板中心高度 Y（米），由下方已叠放钢板真实厚度累加得出。</summary>
    public double PosY { get; set; }

    /// <summary>垛位中心 Z（米）。</summary>
    public double PosZ { get; set; }

    public string HeatNo { get; set; } = string.Empty;

    public string MillName { get; set; } = string.Empty;

    public string StockInTime { get; set; } = string.Empty;

    public string? PretreatTime { get; set; }

    public string? WorkOrderNo { get; set; }

    public string NextProcess { get; set; } = string.Empty;

    public string InspectionCertNo { get; set; } = string.Empty;

    public string SurfaceGrade { get; set; } = string.Empty;
}