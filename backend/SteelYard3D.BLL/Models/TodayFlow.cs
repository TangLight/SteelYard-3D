namespace SteelYard3D.BLL.Models;

/// <summary>确定性演示节拍数据（当日流转量）。</summary>
public class TodayFlow
{
    public int PreStockIn { get; set; }

    public int Pretreated { get; set; }

    public int OutboundCutting { get; set; }

    public int RemnantReturn { get; set; }
}