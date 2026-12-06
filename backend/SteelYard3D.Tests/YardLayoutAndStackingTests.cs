using SteelYard3D.DAL;

namespace SteelYard3D.Tests;

/// <summary>垛位平面布局与前 2000 / 全量 10000 的叠放一致性。</summary>
[Collection("YardData")]
public class YardLayoutAndStackingTests
{
    private const double MaxPlateHalfLengthM = 6.0; // 12m 钢板半长
    private const double MaxPlateHalfWidthM = 1.6;  // 3.2m 钢板半宽

    private readonly YardRepositoryFixture _fixture;

    public YardLayoutAndStackingTests(YardRepositoryFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void PileFootprints_DoNotOverlap()
    {
        var piles = _fixture.Repository.GetPiles();

        Assert.Equal(192, piles.Count);
        Assert.Equal(96, piles.Count(pile => pile.BayId == "BAY-01"));
        Assert.Equal(96, piles.Count(pile => pile.BayId == "BAY-02"));
        Assert.Equal(192, piles.Select(pile => pile.PileId).Distinct().Count());

        for (var i = 0; i < piles.Count; i++)
        {
            for (var j = i + 1; j < piles.Count; j++)
            {
                var a = piles[i];
                var b = piles[j];
                var overlapX = Math.Abs(a.CenterX - b.CenterX) < MaxPlateHalfLengthM * 2;
                var overlapZ = Math.Abs(a.CenterZ - b.CenterZ) < MaxPlateHalfWidthM * 2;
                Assert.False(overlapX && overlapZ, $"垛位 {a.PileId} 与 {b.PileId} 平面包围盒重叠");
            }
        }
    }

    [Fact]
    public void First2000_IsPrefixOf10000_WithContinuousLayersAndExactPosY()
    {
        var small = _fixture.Repository.GetPlates(2000);
        var full = _fixture.Repository.GetPlates(10000);

        Assert.Equal(2000, small.Count);
        Assert.Equal(10000, full.Count);
        Assert.Equal(full.Take(2000).Select(plate => plate.PlateId), small.Select(plate => plate.PlateId));

        var fullLookup = full.ToDictionary(plate => (plate.PileId, plate.LayerIndex));
        foreach (var group in small.GroupBy(plate => plate.PileId))
        {
            var layers = group.Select(plate => plate.LayerIndex).OrderBy(layer => layer).ToList();
            Assert.Equal(Enumerable.Range(1, layers.Count), layers); // 从 1 连续递增

            foreach (var plate in group)
            {
                var counterpart = fullLookup[(plate.PileId, plate.LayerIndex)];
                Assert.Equal(counterpart.PosY, plate.PosY, 6); // 同垛同层高度完全一致
            }
        }
    }

    [Fact]
    public void StackedLayers_AreContiguousWithoutVerticalPenetration()
    {
        var plates = _fixture.Repository.GetPlates(10000);
        var piles = _fixture.Repository.GetPiles().ToDictionary(pile => pile.PileId);

        foreach (var group in plates.GroupBy(plate => plate.PileId))
        {
            var ordered = group.OrderBy(plate => plate.LayerIndex).ToList();
            var pile = piles[group.Key];

            foreach (var plate in ordered)
            {
                Assert.Equal(pile.CenterX, plate.PosX, 6);
                Assert.Equal(pile.CenterZ, plate.PosZ, 6);
                Assert.InRange(plate.LayerIndex, 1, pile.MaxLayers);
            }

            var first = ordered[0];
            Assert.Equal(1, first.LayerIndex);
            var firstBottom = first.PosY - first.ThicknessMm / 2000.0;
            Assert.True(Math.Abs(firstBottom - PlateSeedGenerator.BaseY) < 1e-3, $"首层应坐落于 0.12m 枕木之上：{group.Key}");

            for (var k = 1; k < ordered.Count; k++)
            {
                var lower = ordered[k - 1];
                var upper = ordered[k];
                var lowerTop = lower.PosY + lower.ThicknessMm / 2000.0;
                var upperBottom = upper.PosY - upper.ThicknessMm / 2000.0;
                var gap = upperBottom - lowerTop;

                Assert.True(gap >= -1e-9, $"垛位 {group.Key} 第 {upper.LayerIndex} 层与下层穿模");
                Assert.True(Math.Abs(gap - PlateSeedGenerator.GapY) < 1e-3, $"垛位 {group.Key} 层间缝隙应约为 0.004m，实际 {gap:F4}");
            }
        }
    }
}