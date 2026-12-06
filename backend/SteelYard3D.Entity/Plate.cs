namespace SteelYard3D.Entity;

/// <summary>
/// 钢板实体。
/// 同时承载三维渲染契约字段（PlateRenderItemDto）与详情契约字段（PlateDetailDto），
/// 并对齐原钢材系统 SteelINV / SteelBOM / ASS_Basic 三库的真实字段；由 API 层负责裁剪为对应 DTO。
/// </summary>
public class Plate
{
    /// <summary>确定性生成序号 1..10000（datasetSize=2000 时取前 2000 张）。</summary>
    public int Seq { get; set; }

    /// <summary>主业务键，对应 SteelINV.UniqNo。</summary>
    public string PlateId { get; set; } = string.Empty;

    /// <summary>显示板号。</summary>
    public string PlateNo { get; set; } = string.Empty;

    /// <summary>SteelINV.UniqNo（唯一钢板号）。</summary>
    public string UniqNo { get; set; } = string.Empty;

    /// <summary>SteelINV.PatNo（材料编号）。</summary>
    public string PatNo { get; set; } = string.Empty;

    /// <summary>SteelINV.BatchNo（钢印号）。</summary>
    public string BatchNo { get; set; } = string.Empty;

    /// <summary>SteelINV.ShipNo（船号）。</summary>
    public string ShipNo { get; set; } = string.Empty;

    /// <summary>SteelINV.SourceShip（源船号）。</summary>
    public string SourceShip { get; set; } = string.Empty;

    /// <summary>SteelINV.BlockNo（分段号）。</summary>
    public string BlockNo { get; set; } = string.Empty;

    /// <summary>SteelINV.CLSCD（船级）。</summary>
    public string Clscd { get; set; } = string.Empty;

    /// <summary>SteelINV.ITQLT（材质）。</summary>
    public string Itqlt { get; set; } = string.Empty;

    /// <summary>组合显示值：CLSCD + '-' + ITQLT（如 CCS-AH36）。</summary>
    public string Grade { get; set; } = string.Empty;

    /// <summary>三维渲染归并状态，取值见 <see cref="PlateStatuses"/>。</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>SteelINV.Status 数据库原始值（如：在库 / 预处理）。</summary>
    public string RawStatus { get; set; } = string.Empty;

    /// <summary>SteelINV.PlateType（整板 / 余料）。</summary>
    public string? PlateType { get; set; }

    /// <summary>SteelINV.IsUrgentPlate / RMCHK 归并出的紧急资材标记。</summary>
    public bool IsUrgent { get; set; }

    /// <summary>SteelINV.IsQualified（质检合格标记；null 表示未检）。</summary>
    public bool? IsQualified { get; set; }

    /// <summary>SteelINV.IsAbnormal（异常标记）。</summary>
    public bool IsAbnormal { get; set; }

    /// <summary>垛位唯一键：BAY-AREA-LOCATION。</summary>
    public string PileId { get; set; } = string.Empty;

    /// <summary>SteelINV.BAY（跨间原始值）。</summary>
    public string Bay { get; set; } = string.Empty;

    /// <summary>SteelINV.AREA（区域原始值）。</summary>
    public string Area { get; set; } = string.Empty;

    /// <summary>SteelINV.LOCATION（位置原始值）。</summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>同一垛位内自下而上的层号，从 1 开始。</summary>
    public int LayerIndex { get; set; }

    public int LengthMm { get; set; }

    public int WidthMm { get; set; }

    public int ThicknessMm { get; set; }

    /// <summary>SteelINV.Weight 原始重量（千克 kg）。</summary>
    public double WeightKg { get; set; }

    /// <summary>折算吨重（WeightKg / 1000），保留 3 位小数。</summary>
    public double WeightTons { get; set; }

    /// <summary>垛位中心 X（米）。</summary>
    public double PosX { get; set; }

    /// <summary>钢板中心高度 Y（米），由下方已叠放钢板真实厚度累加得出。</summary>
    public double PosY { get; set; }

    /// <summary>垛位中心 Z（米）。</summary>
    public double PosZ { get; set; }

    /// <summary>SteelINV.HeatNo（炉批号）。</summary>
    public string HeatNo { get; set; } = string.Empty;

    /// <summary>SteelINV.Supplier（钢厂/供应商）。</summary>
    public string MillName { get; set; } = string.Empty;

    /// <summary>SteelINV.OperateTime（入库/操作时间）。</summary>
    public string StockInTime { get; set; } = string.Empty;

    /// <summary>SteelBOM.Plan_Ass.PreTreatFinish（预处理完成时间）。</summary>
    public string? PretreatTime { get; set; }

    /// <summary>SteelBOM.SteelMaterials.WONo（加工工单号）。</summary>
    public string? WorkOrderNo { get; set; }

    /// <summary>SteelBOM.SteelMaterials.NestID（套料板编号）。</summary>
    public string? NestId { get; set; }

    /// <summary>SteelBOM.SteelMaterials.CuttingType（切割方式）。</summary>
    public string? CuttingType { get; set; }

    /// <summary>SteelINV.Cutting_Station（切割工位）。</summary>
    public string? CuttingStation { get; set; }

    /// <summary>SteelBOM.SteelMaterials.Flow（流向）。</summary>
    public string? Flow { get; set; }

    /// <summary>综合下道去向展示。</summary>
    public string NextProcess { get; set; } = string.Empty;

    /// <summary>SteelINV.CertNo（质量证明书号）。</summary>
    public string InspectionCertNo { get; set; } = string.Empty;

    /// <summary>质检状态（合格 / 未质检 / 不合格）。</summary>
    public string SurfaceGrade { get; set; } = string.Empty;

    /// <summary>SteelINV.CarNo（车船号）。</summary>
    public string? CarNo { get; set; }

    /// <summary>ASS_Basic.ProjectInfo.ProjectNo（工程号）。</summary>
    public string? ProjectNo { get; set; }

    /// <summary>ASS_Basic.AssemblyInfo.AssDSC（分段描述）。</summary>
    public string? AssDsc { get; set; }

    /// <summary>ASS_Basic.Yard.Name（厂区名称）。</summary>
    public string? YardName { get; set; }

    /// <summary>Layout.Type（堆位类型）。</summary>
    public string? LayoutType { get; set; }

    /// <summary>SteelINV.ISSTP（资材区分）。</summary>
    public string? IsStp { get; set; }

    /// <summary>SteelINV.MoveDate（移动日期）。</summary>
    public string? MoveDate { get; set; }

    /// <summary>SteelINV.MoveDatePlanTime（计划移动指定时间）。</summary>
    public string? MoveDatePlanTime { get; set; }

    /// <summary>SteelINV.MoveDatePlanner（移动指定人）。</summary>
    public string? MoveDatePlanner { get; set; }

    /// <summary>SteelINV.INVRMDSC / RMDSC（库存备注）。</summary>
    public string? InvRemark { get; set; }

    /// <summary>SteelBOM.SteelMaterials.RMDSC（取材备注）。</summary>
    public string? BomRemark { get; set; }

    /// <summary>HistoryMove 移库履历记录（详情接口按需回填）。</summary>
    public List<MoveHistoryRecord> MoveHistory { get; set; } = new();
}
