namespace SteelYard3D.Entity;

/// <summary>
/// 船号字典（全部为虚构演示船号，严禁引入真实船企/客户数据）。
/// </summary>
public static class ShipCatalog
{
    /// <summary>四条虚构演示船号（固定顺序）。</summary>
    public static readonly IReadOnlyList<string> ShipNos = new[] { "H8001", "H8002", "H8003", "H8004" };

    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["H8001"] = "16000TEU 集装箱船",
        ["H8002"] = "17.4万方 LNG 运输船",
        ["H8003"] = "9500车 PCTC 汽车滚装船",
        ["H8004"] = "11万吨阿芙拉型油轮",
    };

    /// <summary>按船号获取船名，未知船号返回占位文本。</summary>
    public static string GetName(string shipNo) => Names.TryGetValue(shipNo, out var name) ? name : "未知船号";
}