namespace SteelYard3D.Entity;

/// <summary>钢材三库默认库名与默认在库过滤规则（可被 appsettings 配置覆盖，严禁硬编码库名）。</summary>
public static class SteelDbDefaults
{
    public const string SteelManagement = "SteelManagement";

    public const string SteelBom = "SteelBOM";

    public const string AssBasic = "ASS_Basic";

    /// <summary>是否要求 SteelINV.IsValid = 1。</summary>
    public const bool RequireIsValid = true;

    /// <summary>视为"已出库/不可见"的原始状态值。</summary>
    public static readonly IReadOnlyList<string> ExcludedStatuses = new[]
    {
        "出库", "已出库", "已切割", "已切割完",
    };
}
