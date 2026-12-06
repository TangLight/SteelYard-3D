using System.Diagnostics;
using SteelYard3D.Entity;

namespace SteelYard3D.Tests;

/// <summary>钢板筛选、单板详情、KPI 统计与跨间层数。</summary>
[Collection("YardData")]
public class PlateQueryAndKpiTests
{
    private readonly YardRepositoryFixture _fixture;

    public PlateQueryAndKpiTests(YardRepositoryFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void Filters_AreExact_AndEmptyStringsAreIgnored()
    {
        var all = _fixture.PlateSer.GetPlates(10000, null, null, null);
        Assert.Equal(10000, all.Count);

        var byShip = _fixture.PlateSer.GetPlates(10000, "H8001", null, null);
        Assert.NotEmpty(byShip);
        Assert.All(byShip, plate => Assert.Equal("H8001", plate.ShipNo));
        Assert.Equal(all.Count(plate => plate.ShipNo == "H8001"), byShip.Count);

        var byGrade = _fixture.PlateSer.GetPlates(10000, null, "CCS-AH36", null);
        Assert.NotEmpty(byGrade);
        Assert.All(byGrade, plate => Assert.Equal("CCS-AH36", plate.Grade));

        var remnants = _fixture.PlateSer.GetPlates(10000, null, null, PlateStatuses.Remnant);
        Assert.NotEmpty(remnants);
        Assert.All(remnants, plate => Assert.Equal(PlateStatuses.Remnant, plate.Status));
        Assert.All(remnants, plate => Assert.InRange(plate.LengthMm, 2200, 5500));

        // 空字符串等价于忽略该筛选条件
        Assert.Equal(2000, _fixture.PlateSer.GetPlates(2000, string.Empty, string.Empty, string.Empty).Count);
        Assert.Equal(2000, _fixture.PlateSer.GetPlates(2000, null, null, null).Count);

        var combined = _fixture.PlateSer.GetPlates(10000, "H8002", "CCS-DH36", PlateStatuses.InStock);
        Assert.All(combined, plate =>
        {
            Assert.Equal("H8002", plate.ShipNo);
            Assert.Equal("CCS-DH36", plate.Grade);
            Assert.Equal(PlateStatuses.InStock, plate.Status);
        });
        Assert.Equal(
            all.Count(plate => plate.ShipNo == "H8002" && plate.Grade == "CCS-DH36" && plate.Status == PlateStatuses.InStock),
            combined.Count);
    }

    [Fact]
    public void DatasetSize_IsNormalizedToSupportedSizes()
    {
        Assert.Equal(2000, _fixture.PlateSer.GetPlates(0, null, null, null).Count);
        Assert.Equal(2000, _fixture.PlateSer.GetPlates(2000, null, null, null).Count);
        Assert.Equal(10000, _fixture.PlateSer.GetPlates(6000, null, null, null).Count);
        Assert.Equal(10000, _fixture.PlateSer.GetPlates(10000, null, null, null).Count);
    }

    [Fact]
    public void PlateDetail_ReturnsPlateAndNullForUnknownId()
    {
        var sample = _fixture.PlateSer.GetPlates(2000, null, null, null)[0];
        var detail = _fixture.PlateSer.GetPlateById(sample.PlateId);

        Assert.NotNull(detail);
        Assert.Equal(sample.PlateId, detail!.PlateId);
        Assert.Equal(sample.PileId, detail.PileId);
        Assert.Equal(sample.LayerIndex, detail.LayerIndex);
        Assert.Equal(sample.PosY, detail.PosY);
        Assert.False(string.IsNullOrWhiteSpace(detail.HeatNo));
        Assert.False(string.IsNullOrWhiteSpace(detail.NextProcess));

        Assert.Null(_fixture.PlateSer.GetPlateById("PL-99999"));
        Assert.Null(_fixture.PlateSer.GetPlateById("   "));
    }

    [Fact]
    public void Kpi_IsConsistentWithPlateData()
    {
        foreach (var size in new[] { 2000, 10000 })
        {
            var plates = _fixture.Repository.GetPlates(size);
            var kpi = _fixture.YardSer.GetKpi(size);

            Assert.Equal(size, kpi.DatasetSize);
            Assert.Equal(size, kpi.TotalPlates);
            Assert.Equal(192, kpi.TotalPiles);
            Assert.Equal(Math.Round(plates.Sum(plate => plate.WeightTons), 3), kpi.TotalWeightTons, 3);

            var occupied = plates.Select(plate => plate.PileId).Distinct().Count();
            Assert.Equal(occupied, kpi.OccupiedPiles);
            Assert.Equal(Math.Round(occupied * 100.0 / 192, 1), kpi.PileOccupancyRate, 1);
            Assert.InRange(kpi.PileOccupancyRate, 0d, 100d);

            Assert.Equal(PlateStatuses.All.Count, kpi.ByStatus.Count);
            Assert.Equal(size, kpi.ByStatus.Values.Sum());
            foreach (var status in PlateStatuses.All)
            {
                Assert.Equal(plates.Count(plate => plate.Status == status), kpi.ByStatus[status]);
            }

            Assert.Equal(ShipCatalog.ShipNos.Count, kpi.ByShip.Count);
            Assert.Equal(size, kpi.ByShip.Sum(ship => ship.Count));
            foreach (var ship in kpi.ByShip)
            {
                Assert.Equal(ShipCatalog.GetName(ship.ShipNo), ship.ShipName);
                Assert.Equal(plates.Count(plate => plate.ShipNo == ship.ShipNo), ship.Count);
                Assert.Equal(
                    Math.Round(plates.Where(plate => plate.ShipNo == ship.ShipNo).Sum(plate => plate.WeightTons), 3),
                    ship.WeightTons,
                    3);
            }

            Assert.Equal(kpi.ByStatus[PlateStatuses.PendingInspect], kpi.TodayFlow.PreStockIn);
            Assert.Equal(kpi.ByStatus[PlateStatuses.Pretreated], kpi.TodayFlow.Pretreated);
            Assert.Equal(kpi.ByStatus[PlateStatuses.ReservedWO], kpi.TodayFlow.OutboundCutting);
            Assert.Equal(kpi.ByStatus[PlateStatuses.Remnant], kpi.TodayFlow.RemnantReturn);
        }
    }

    [Fact]
    public void Bays_Expose192PilesWithDynamicLayers()
    {
        var bays2000 = _fixture.YardSer.GetBays(2000);
        var bays10000 = _fixture.YardSer.GetBays(10000);

        Assert.Equal(2, bays2000.Count);
        Assert.Equal(192, bays2000.Sum(bay => bay.Piles.Count));
        Assert.All(bays2000.SelectMany(bay => bay.Piles), pile => Assert.Equal(60, pile.MaxLayers));
        Assert.All(bays2000.SelectMany(bay => bay.Piles), pile => Assert.InRange(pile.CurrentLayers, 1, 60));

        var layers2000 = bays2000.SelectMany(bay => bay.Piles).ToDictionary(pile => pile.PileId, pile => pile.CurrentLayers);
        foreach (var pile in bays10000.SelectMany(bay => bay.Piles))
        {
            Assert.True(pile.CurrentLayers > layers2000[pile.PileId], $"全量数据集层数应更多：{pile.PileId}");
        }

        var bay01 = bays2000.Single(bay => bay.BayId == "BAY-01");
        Assert.Equal(68, bay01.CraneRestX);
        Assert.Equal(32, bay01.CraneSpanZ);
        Assert.Equal(14, bay01.CraneRailHeightY);
    }

    [Fact]
    public void FullDatasetQuery_CompletesWellUnder100ms()
    {
        _fixture.PlateSer.GetPlates(10000, null, null, null); // 预热，排除 JIT 影响

        var stopwatch = Stopwatch.StartNew();
        var plates = _fixture.PlateSer.GetPlates(10000, null, null, null);
        stopwatch.Stop();

        Assert.Equal(10000, plates.Count);
        Assert.True(stopwatch.ElapsedMilliseconds < 100, $"10000 张查询耗时 {stopwatch.ElapsedMilliseconds}ms，应 < 100ms");
    }
}