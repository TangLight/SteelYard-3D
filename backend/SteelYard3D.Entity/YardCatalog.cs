namespace SteelYard3D.Entity;

/// <summary>
/// 堆场静态台账：跨间、GIS 分区与垛位网格生成规则。
/// 全局坐标系：X = 跨间长度方向，Y = 垂直地面向上，Z = 跨度宽度方向，单位米（1 unit = 1m）。
/// </summary>
public static class YardCatalog
{
    /// <summary>垛位最大叠放层数。</summary>
    public const int MaxLayersPerPile = 60;

    /// <summary>演示厂区名称（对应 ASS_Basic.dbo.Yard.Name）。</summary>
    public const string DemoYardName = "一号智能钢板堆场";

    /// <summary>演示堆位类型（对应 Layout.Type）。</summary>
    public const string DemoShelfType = "库存区";

    public const int ColumnsPerBay = 16;

    public const int RowsPerBay = 6;

    /// <summary>列中心 X 间距（米）。</summary>
    public const double ColumnSpacingX = 13.2;

    /// <summary>行中心 Z 间距（米）。</summary>
    public const double RowSpacingZ = 4.6;

    /// <summary>首列中心相对 originX 偏移（米）。</summary>
    public const double FirstColumnOffsetX = 10.5;

    /// <summary>首行中心相对 originZ 偏移（米）。</summary>
    public const double FirstRowOffsetZ = 3.5;

    /// <summary>两个跨间静态定义。</summary>
    public static readonly IReadOnlyList<Bay> Bays = new[]
    {
        new Bay
        {
            BayId = "BAY-01",
            BayLetter = "A",
            Name = "A跨（中厚船板区）",
            YardName = DemoYardName,
            OriginX = 10,
            OriginZ = 6,
            LengthX = 220,
            WidthZ = 30,
            CraneSpanZ = 32,
            CraneRailHeightY = 14,
            CraneRestX = 68,
        },
        new Bay
        {
            BayId = "BAY-02",
            BayLetter = "B",
            Name = "B跨（薄板与预处理缓冲跨）",
            YardName = DemoYardName,
            OriginX = 10,
            OriginZ = 44,
            LengthX = 220,
            WidthZ = 30,
            CraneSpanZ = 32,
            CraneRailHeightY = 14,
            CraneRestX = 158,
        },
    };

    /// <summary>五个船厂分区静态定义（平面米制矩形范围）。</summary>
    public static readonly IReadOnlyList<GisZone> GisZones = new[]
    {
        new GisZone
        {
            ZoneId = "ZONE-QUAY-01",
            Name = "舾装与钢材接卸码头",
            Category = "quayside",
            Height = 4.5,
            Interactive = false,
            Description = "钢板驳船接卸与舾装件中转码头",
            MinX = -75, MaxX = -12, MinZ = -5, MaxZ = 90,
        },
        new GisZone
        {
            ZoneId = "ZONE-YARD-A",
            Name = "一号智能钢板堆场",
            Category = "steel_yard",
            Height = 18.5,
            Interactive = true,
            Description = "双跨龙门吊智能钢板堆场，支持分拣与三维作业指导",
            MinX = 0, MaxX = 240, MinZ = 0, MaxZ = 80,
        },
        new GisZone
        {
            ZoneId = "ZONE-PRETREAT-01",
            Name = "钢板抛丸喷漆预处理车间",
            Category = "pretreatment",
            Height = 14.0,
            Interactive = false,
            Description = "钢板抛丸除锈与车间底漆预处理线",
            MinX = 254, MaxX = 334, MinZ = 4, MaxZ = 40,
        },
        new GisZone
        {
            ZoneId = "ZONE-CUTTING-01",
            Name = "数控等离子切割下料车间",
            Category = "cutting_shop",
            Height = 16.0,
            Interactive = false,
            Description = "数控等离子切割下料与零件分拣车间",
            MinX = 254, MaxX = 354, MinZ = 46, MaxZ = 86,
        },
        new GisZone
        {
            ZoneId = "ZONE-BLOCK-01",
            Name = "平面分段装焊车间",
            Category = "block_shop",
            Height = 24.0,
            Interactive = false,
            Description = "平面分段流水线装焊与总组场地",
            MinX = 15, MaxX = 225, MinZ = 96, MaxZ = 154,
        },
    };

    /// <summary>
    /// 构建全部垛位（两跨 × 16 列 × 6 行 = 192 个）。
    /// 生成顺序固定为：跨间 → 列（X 向） → 行（Z 向），供播种与业务层共用，确保层号/坐标完全一致。
    /// </summary>
    public static List<Pile> BuildPiles()
    {
        var piles = new List<Pile>(Bays.Count * ColumnsPerBay * RowsPerBay);
        foreach (var bay in Bays)
        {
            for (var col = 1; col <= ColumnsPerBay; col++)
            {
                // 第 col 列中心 X = originX + 10.5 + (col-1) × 13.2
                var centerX = bay.OriginX + FirstColumnOffsetX + (col - 1) * ColumnSpacingX;
                for (var row = 1; row <= RowsPerBay; row++)
                {
                    // 第 row 行中心 Z = originZ + 3.5 + (row-1) × 4.6
                    var centerZ = bay.OriginZ + FirstRowOffsetZ + (row - 1) * RowSpacingZ;
                    piles.Add(new Pile
                    {
                        PileId = $"{bay.BayLetter}-{row:D2}-{col:D2}",
                        BayId = bay.BayId,
                        Bay = bay.BayLetter,
                        Area = row.ToString("D2"),
                        Location = col.ToString("D2"),
                        Row = row,
                        Col = col,
                        CenterX = Math.Round(centerX, 3),
                        CenterZ = Math.Round(centerZ, 3),
                        MaxLayers = MaxLayersPerPile,
                        LayoutType = DemoShelfType,
                        YardName = DemoYardName,
                    });
                }
            }
        }

        return piles;
    }
}
