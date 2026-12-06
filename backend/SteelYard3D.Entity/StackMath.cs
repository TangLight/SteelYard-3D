namespace SteelYard3D.Entity;

/// <summary>
/// 叠放几何数学工具：垛位内层号与钢板中心高度的确定性推导（供播种、移垛重算、SqlServer 读取共用）。
/// </summary>
public static class StackMath
{
    /// <summary>枕木垫高（米）。</summary>
    public const double BaseY = 0.12;

    /// <summary>层间垫木/空气微缝（米）。</summary>
    public const double GapY = 0.004;

    /// <summary>钢材密度（吨/立方米）。</summary>
    public const double DensitySteel = 7.85;

    /// <summary>按毫米尺寸推算理论吨重（长m × 宽m × 厚m × 7.85），保留 3 位小数。</summary>
    public static double ComputeWeightTons(int lengthMm, int widthMm, int thicknessMm)
    {
        var tons = lengthMm / 1000.0 * widthMm / 1000.0 * thicknessMm / 1000.0 * DensitySteel;
        return Math.Round(tons, 3);
    }

    /// <summary>
    /// 重算一个垛位内钢板的 LayerIndex（自下而上 1..n）与 PosY（叠放高度）。
    /// 入参按当前 LayerIndex 升序排列后逐层累加真实厚度与层间微缝。
    /// </summary>
    public static void RecomputeStack(IEnumerable<Plate> pilePlates, double centerX, double centerZ)
    {
        var ordered = pilePlates
            .OrderBy(plate => plate.LayerIndex)
            .ThenBy(plate => plate.Seq)
            .ToList();

        var topY = BaseY;
        for (var index = 0; index < ordered.Count; index++)
        {
            var plate = ordered[index];
            var thicknessM = plate.ThicknessMm / 1000.0;
            plate.LayerIndex = index + 1;
            plate.PosY = Math.Round(topY + thicknessM / 2.0, 4);
            plate.PosX = centerX;
            plate.PosZ = centerZ;
            topY = topY + thicknessM + GapY;
        }
    }
}
