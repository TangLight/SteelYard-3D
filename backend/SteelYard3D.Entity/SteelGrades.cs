namespace SteelYard3D.Entity;

/// <summary>
/// 公开船级钢级字典（全部为公开造船规范牌号）。
/// </summary>
public static class SteelGrades
{
    public static readonly IReadOnlyList<string> All = new[]
    {
        "CCS-A", "CCS-B", "CCS-AH36", "CCS-DH36", "CCS-EH36",
    };
}