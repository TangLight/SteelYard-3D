using SteelYard3D.DAL;

namespace SteelYard3D.Tests;

/// <summary>SQL 库名清洗器与动态跨间 / 垛位排布器的纯函数单测（不依赖数据库）。</summary>
public class LayoutUtilityTests
{
    [Theory]
    [InlineData("SteelBOM", "SteelBOM")]
    [InlineData("[SteelBOM]", "SteelBOM")]
    [InlineData(" ASS_Basic ", "ASS_Basic")]
    [InlineData("Steel;DROP TABLE--", "SteelDROPTABLE")]
    [InlineData("[[a]]b", "ab")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Sanitize_KeepsOnlyLettersDigitsAndUnderscore(string? raw, string expected)
    {
        Assert.Equal(expected, SqlIdentifierSanitizer.Sanitize(raw));
    }

    [Fact]
    public void Quote_And_Qualified_BuildSafeBracketedIdentifiers()
    {
        Assert.Equal("[ASS_Basic]", SqlIdentifierSanitizer.Quote("ASS_Basic"));
        Assert.Equal("[SteelManagement].[dbo].[SteelINV]", SqlIdentifierSanitizer.Qualified("SteelManagement", "SteelINV"));
        Assert.Equal("[dbo].[Layout]", SqlIdentifierSanitizer.Qualified(null, "Layout"));
        Assert.Equal("[BadDb].[dbo].[T]", SqlIdentifierSanitizer.Qualified("Bad];Db", "T"));
    }

    [Fact]
    public void NaturalCompare_OrdersNumbersNumerically()
    {
        Assert.True(YardLayoutArranger.NaturalCompare("2", "10") < 0);
        Assert.True(YardLayoutArranger.NaturalCompare("10", "2") > 0);
        Assert.Equal(0, YardLayoutArranger.NaturalCompare("03", "3"));
        Assert.True(YardLayoutArranger.NaturalCompare("A1", "A2") < 0);
    }

    [Fact]
    public void Arrange_ProducesNonOverlappingMeterGrid_ForArbitraryMultiBayCells()
    {
        var cells = new List<YardLayoutCell>();
        foreach (var area in new[] { "1", "2", "10" })
        {
            foreach (var location in new[] { "1", "2", "3" })
            {
                cells.Add(new YardLayoutCell("A", area, location, "库存区", "一号智能钢板堆场"));
            }
        }

        foreach (var area in new[] { "1", "2" })
        {
            foreach (var location in new[] { "1", "2" })
            {
                cells.Add(new YardLayoutCell("B", area, location, "库存区", null));
            }
        }

        // SteelINV 实际存在但 Layout 未登记的垛位也应自动补入
        cells.Add(new YardLayoutCell("B", "3", "3", null, null));

        var bays = YardLayoutArranger.ArrangeBays(cells);
        Assert.Equal(2, bays.Count);
        Assert.Equal("A", bays[0].BayLetter);
        Assert.Equal("B", bays[1].BayLetter);

        // 相邻跨间沿 +Z 依次排布并留缝，龙门吊跨度大于跨宽
        Assert.True(bays[1].OriginZ >= bays[0].OriginZ + bays[0].WidthZ, "相邻跨间应留缝不重叠");
        Assert.True(bays[0].CraneSpanZ > bays[0].WidthZ);

        var piles = YardLayoutArranger.Arrange(cells, bays);
        Assert.Equal(3 * 3 + 3 * 3, piles.Count);
        Assert.Equal(piles.Count, piles.Select(pile => pile.PileId).Distinct().Count());

        // 位置字段一致性：pileId = BAY-Area-Location
        Assert.All(piles, pile => Assert.Equal($"{pile.Bay}-{pile.Area}-{pile.Location}", pile.PileId));

        // 任意两垛中心不重合、平面包围盒不重叠（列距 13.2m > 12m，行距 4.6m > 3.2m）
        for (var i = 0; i < piles.Count; i++)
        {
            for (var j = i + 1; j < piles.Count; j++)
            {
                var dx = Math.Abs(piles[i].CenterX - piles[j].CenterX);
                var dz = Math.Abs(piles[i].CenterZ - piles[j].CenterZ);
                Assert.False(dx < 1e-9 && dz < 1e-9, $"垛位 {piles[i].PileId} 与 {piles[j].PileId} 中心重合");
                Assert.False(dx < 6.0 * 2 && dz < 1.6 * 2, $"垛位 {piles[i].PileId} 与 {piles[j].PileId} 包围盒重叠");
            }
        }

        // 自然序："1" < "2" < "10"（Area 映射到 Z 行且递增）
        var bayAPiles = piles.Where(pile => pile.BayId == bays[0].BayId).ToList();
        double Z(string area) => bayAPiles.First(pile => pile.Area == area).CenterZ;
        Assert.True(Z("1") < Z("2"));
        Assert.True(Z("2") < Z("10"));
    }
}
