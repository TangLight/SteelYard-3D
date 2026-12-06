using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>布局单元：来自 Layout 或 SteelINV 的真实 (BAY, Area, Location)。</summary>
public readonly record struct YardLayoutCell(string Bay, string Area, string Location, string? LayoutType, string? YardName);

/// <summary>
/// 动态跨间与垛位三维坐标排布器（原表无米制 X/Z 坐标，由本器推导）。
/// 规则：按 BAY 分跨（跨间沿 +Z 依次排布、自动留缝避免相邻跨重叠）；
///       跨内 Area 自然序映射到 Z 行（行距 4.6m），Location 自然序映射到 X 列（列距 13.2m），
///       生成无重叠的三维米制网格；堆位唯一键 pileId = BAY-Area-Location。
/// </summary>
public static class YardLayoutArranger
{
    /// <summary>列中心 X 间距（米）。</summary>
    public const double ColumnSpacingX = 13.2;

    /// <summary>行中心 Z 间距（米）。</summary>
    public const double RowSpacingZ = 4.6;

    /// <summary>首列中心相对 originX 偏移（米）。</summary>
    public const double FirstColumnOffsetX = 10.5;

    /// <summary>首行中心相对 originZ 偏移（米）。</summary>
    public const double FirstRowOffsetZ = 3.5;

    /// <summary>首跨 originX（米）。</summary>
    public const double FirstBayOriginX = 10.0;

    /// <summary>首跨 originZ（米）。</summary>
    public const double FirstBayOriginZ = 6.0;

    /// <summary>相邻跨间之间的安全间隙（米）。</summary>
    public const double BayGapZ = 6.0;

    /// <summary>龙门吊跨度相对跨宽的额外跨度（米）。</summary>
    public const double CraneSpanPaddingZ = 2.0;

    /// <summary>龙门吊轨道高度（米）。</summary>
    public const double CraneRailHeightY = 14.0;

    /// <summary>垛位最大叠放层数。</summary>
    public const int MaxLayersPerPile = 60;

    /// <summary>按真实 (BAY, Area, Location) 集合推导跨间定义。</summary>
    public static IReadOnlyList<Bay> ArrangeBays(IEnumerable<YardLayoutCell> cells)
    {
        var groups = GroupByBay(cells);
        var bays = new List<Bay>(groups.Count);
        var originZ = FirstBayOriginZ;

        for (var bi = 0; bi < groups.Count; bi++)
        {
            var group = groups[bi];
            var rowCount = Math.Max(group.Areas.Count, 1);
            var colCount = Math.Max(group.Locations.Count, 1);
            var widthZ = (rowCount - 1) * RowSpacingZ + 2 * FirstRowOffsetZ;
            var lengthX = (colCount - 1) * ColumnSpacingX + 2 * FirstColumnOffsetX;

            bays.Add(new Bay
            {
                BayId = $"BAY-{bi + 1:D2}",
                BayLetter = group.Bay,
                Name = group.Bay + "跨",
                YardName = group.YardName,
                OriginX = FirstBayOriginX,
                OriginZ = originZ,
                LengthX = lengthX,
                WidthZ = widthZ,
                CraneSpanZ = widthZ + CraneSpanPaddingZ,
                CraneRailHeightY = CraneRailHeightY,
                CraneRestX = FirstBayOriginX + lengthX / 2.0,
            });

            originZ += widthZ + BayGapZ;
        }

        return bays;
    }

    /// <summary>按真实集合生成全部垛位（内部自动先推导跨间）。</summary>
    public static IReadOnlyList<Pile> Arrange(IEnumerable<YardLayoutCell> cells)
    {
        var cellList = cells as IList<YardLayoutCell> ?? cells.ToList();
        return Arrange(cellList, ArrangeBays(cellList));
    }

    /// <summary>依据给定跨间定义生成全部垛位。</summary>
    public static IReadOnlyList<Pile> Arrange(IEnumerable<YardLayoutCell> cells, IReadOnlyList<Bay> bays)
    {
        var bayByLetter = new Dictionary<string, Bay>(StringComparer.Ordinal);
        foreach (var bay in bays)
        {
            bayByLetter[bay.BayLetter] = bay;
        }

        var groups = GroupByBay(cells);
        var piles = new List<Pile>();
        foreach (var group in groups)
        {
            if (!bayByLetter.TryGetValue(group.Bay, out var bay))
            {
                continue;
            }

            for (var rowIndex = 0; rowIndex < group.Areas.Count; rowIndex++)
            {
                for (var colIndex = 0; colIndex < group.Locations.Count; colIndex++)
                {
                    var area = group.Areas[rowIndex];
                    var location = group.Locations[colIndex];
                    group.Cells.TryGetValue((area, location), out var cell);

                    piles.Add(new Pile
                    {
                        PileId = group.Bay + "-" + area + "-" + location,
                        BayId = bay.BayId,
                        Bay = group.Bay,
                        Area = area,
                        Location = location,
                        Row = rowIndex + 1,
                        Col = colIndex + 1,
                        CenterX = Math.Round(bay.OriginX + FirstColumnOffsetX + colIndex * ColumnSpacingX, 3),
                        CenterZ = Math.Round(bay.OriginZ + FirstRowOffsetZ + rowIndex * RowSpacingZ, 3),
                        MaxLayers = MaxLayersPerPile,
                        LayoutType = cell.LayoutType,
                        YardName = string.IsNullOrWhiteSpace(cell.YardName) ? bay.YardName : cell.YardName,
                    });
                }
            }
        }

        return piles;
    }

    /// <summary>自然序比较："2" &lt; "10"，字母不区分大小写。</summary>
    public static int NaturalCompare(string? a, string? b)
    {
        a ??= string.Empty;
        b ??= string.Empty;
        var i = 0;
        var j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                var si = i;
                var sj = j;
                while (i < a.Length && char.IsDigit(a[i]))
                {
                    i++;
                }

                while (j < b.Length && char.IsDigit(b[j]))
                {
                    j++;
                }

                var na = long.Parse(a.Substring(si, i - si));
                var nb = long.Parse(b.Substring(sj, j - sj));
                if (na != nb)
                {
                    return na.CompareTo(nb);
                }
            }
            else
            {
                var ca = char.ToUpperInvariant(a[i]);
                var cb = char.ToUpperInvariant(b[j]);
                if (ca != cb)
                {
                    return ca.CompareTo(cb);
                }

                i++;
                j++;
            }
        }

        return (a.Length - i).CompareTo(b.Length - j);
    }

    private static List<BayGroup> GroupByBay(IEnumerable<YardLayoutCell> cells)
    {
        var map = new Dictionary<string, BayGroup>(StringComparer.Ordinal);
        var order = new List<string>();

        foreach (var cell in cells)
        {
            var bay = (cell.Bay ?? string.Empty).Trim();
            var area = (cell.Area ?? string.Empty).Trim();
            var location = (cell.Location ?? string.Empty).Trim();
            if (bay.Length == 0 || location.Length == 0)
            {
                continue;
            }

            if (!map.TryGetValue(bay, out var group))
            {
                group = new BayGroup { Bay = bay };
                map[bay] = group;
                order.Add(bay);
            }

            group.YardName ??= string.IsNullOrWhiteSpace(cell.YardName) ? null : cell.YardName;
            var key = (area, location);
            if (!group.Cells.ContainsKey(key))
            {
                group.Cells[key] = cell;
            }
        }

        var comparer = Comparer<string>.Create(NaturalCompare);
        var result = new List<BayGroup>(order.Count);
        foreach (var bay in order.OrderBy(value => value, comparer))
        {
            var group = map[bay];
            group.Areas = group.Cells.Keys
                .Select(key => key.Item1)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, comparer)
                .ToList();
            group.Locations = group.Cells.Keys
                .Select(key => key.Item2)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, comparer)
                .ToList();
            result.Add(group);
        }

        return result;
    }

    private sealed class BayGroup
    {
        public string Bay { get; init; } = string.Empty;

        public string? YardName { get; set; }

        public List<string> Areas { get; set; } = new();

        public List<string> Locations { get; set; } = new();

        public Dictionary<(string, string), YardLayoutCell> Cells { get; } = new();
    }
}
