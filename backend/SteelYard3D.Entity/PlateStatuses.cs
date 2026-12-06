namespace SteelYard3D.Entity;

/// <summary>
/// 钢板状态常量（与前端 frontend/src/types/yard.ts 的 PlateStatus 联合类型严格一致）。
/// 注意：JSON 序列化后必须保持原始字符串（PascalCase），严禁改写为 camelCase。
/// </summary>
public static class PlateStatuses
{
    /// <summary>待检（琥珀色）。</summary>
    public const string PendingInspect = "PendingInspect";

    /// <summary>在库合格（海蓝色）。</summary>
    public const string InStock = "InStock";

    /// <summary>已抛丸预处理（青绿色）。</summary>
    public const string Pretreated = "Pretreated";

    /// <summary>工单锁定待出库（亮橙色）。</summary>
    public const string ReservedWO = "ReservedWO";

    /// <summary>余料板（紫红色）。</summary>
    public const string Remnant = "Remnant";

    /// <summary>全部状态（固定顺序，用于 KPI 汇总）。</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        PendingInspect, InStock, Pretreated, ReservedWO, Remnant,
    };
}