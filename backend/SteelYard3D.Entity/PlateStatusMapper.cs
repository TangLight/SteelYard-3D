namespace SteelYard3D.Entity;

/// <summary>
/// 三维渲染状态归并器：由 SteelINV 原始字段推导 <see cref="PlateStatuses"/> 状态。
/// 规则（顺序敏感）：
///   PlateType == "余料"                       -&gt; Remnant
///   Status    == "预处理"                     -&gt; Pretreated
///   有 WONo 或 IsUrgentPlate 或 RMCHK 为真     -&gt; ReservedWO
///   IsQualified 为空或未检                     -&gt; PendingInspect
///   其余在库                                  -&gt; InStock
/// </summary>
public static class PlateStatusMapper
{
    public const string RemnantText = "余料";

    public const string PretreatedText = "预处理";

    public static string Map(
        string? plateType,
        string? rawStatus,
        string? workOrderNo,
        bool isUrgent,
        bool? isQualified,
        bool reservedByRmchk)
    {
        if (string.Equals(Normalize(plateType), RemnantText, StringComparison.Ordinal))
        {
            return PlateStatuses.Remnant;
        }

        if (string.Equals(Normalize(rawStatus), PretreatedText, StringComparison.Ordinal))
        {
            return PlateStatuses.Pretreated;
        }

        if (!string.IsNullOrWhiteSpace(workOrderNo) || isUrgent || reservedByRmchk)
        {
            return PlateStatuses.ReservedWO;
        }

        if (isQualified is null || isQualified == false)
        {
            return PlateStatuses.PendingInspect;
        }

        return PlateStatuses.InStock;
    }

    /// <summary>组合显示钢级：CLSCD + '-' + ITQLT（任一为空时退化为另一项原值）。</summary>
    public static string CombineGrade(string? clscd, string? itqlt)
    {
        var a = Normalize(clscd);
        var b = Normalize(itqlt);
        if (a.Length == 0)
        {
            return b;
        }

        if (b.Length == 0)
        {
            return a;
        }

        return a + "-" + b;
    }

    private static string Normalize(string? value) => value?.Trim() ?? string.Empty;
}
