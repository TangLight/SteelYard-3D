using SteelYard3D.BLL.Models;
using SteelYard3D.DAL;
using SteelYard3D.Entity;

namespace SteelYard3D.BLL;

/// <summary>
/// 堆场业务服务（公司 *Ser.cs 命名风格）：负责跨间/垛位装配、GIS 分区与 KPI 汇总。
/// </summary>
public class YardSer
{
    /// <summary>小规模演示数据集（默认）。</summary>
    public const int SmallDatasetSize = 2000;

    /// <summary>全量演示数据集。</summary>
    public const int FullDatasetSize = 10000;

    private readonly IYardRepository _repository;

    public YardSer(IYardRepository repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// 数据集规模归一化：仅支持 2000 / 10000；小于 5000 视为 2000，否则视为 10000。
    /// </summary>
    public static int NormalizeDatasetSize(int datasetSize) =>
        datasetSize >= 5000 ? FullDatasetSize : SmallDatasetSize;

    /// <summary>GIS 分区静态台账。</summary>
    public IReadOnlyList<GisZone> GetGisZones() => YardCatalog.GisZones;

    /// <summary>按数据集规模构建两个跨间及其垛位（currentLayers 反映实际叠放层数）。</summary>
    public IReadOnlyList<BayView> GetBays(int datasetSize)
    {
        var size = NormalizeDatasetSize(datasetSize);
        var plates = _repository.GetPlates(size);

        // 每个垛位在当前数据集下的最大层号即实际叠放层数
        var layersByPile = new Dictionary<string, int>();
        foreach (var plate in plates)
        {
            if (!layersByPile.TryGetValue(plate.PileId, out var layers) || plate.LayerIndex > layers)
            {
                layersByPile[plate.PileId] = plate.LayerIndex;
            }
        }

        var piles = _repository.GetPiles();
        var bays = new List<BayView>(YardCatalog.Bays.Count);
        foreach (var bay in YardCatalog.Bays)
        {
            var pileViews = new List<PileView>();
            foreach (var pile in piles)
            {
                if (!string.Equals(pile.BayId, bay.BayId, StringComparison.Ordinal))
                {
                    continue;
                }

                pileViews.Add(new PileView
                {
                    PileId = pile.PileId,
                    BayId = pile.BayId,
                    Row = pile.Row,
                    Col = pile.Col,
                    CenterX = pile.CenterX,
                    CenterZ = pile.CenterZ,
                    MaxLayers = pile.MaxLayers,
                    CurrentLayers = layersByPile.TryGetValue(pile.PileId, out var layers) ? layers : 0,
                });
            }

            bays.Add(new BayView
            {
                BayId = bay.BayId,
                Name = bay.Name,
                OriginX = bay.OriginX,
                OriginZ = bay.OriginZ,
                LengthX = bay.LengthX,
                WidthZ = bay.WidthZ,
                CraneSpanZ = bay.CraneSpanZ,
                CraneRailHeightY = bay.CraneRailHeightY,
                CraneRestX = bay.CraneRestX,
                Piles = pileViews,
            });
        }

        return bays;
    }

    /// <summary>汇总当前数据集规模下的堆场 KPI。</summary>
    public YardKpi GetKpi(int datasetSize)
    {
        var size = NormalizeDatasetSize(datasetSize);
        var plates = _repository.GetPlates(size);

        var totalPiles = _repository.GetPiles().Count;
        var occupiedPiles = plates.Select(plate => plate.PileId).Distinct(StringComparer.Ordinal).Count();

        var byStatus = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var status in PlateStatuses.All)
        {
            byStatus[status] = 0;
        }

        var weightByShip = new Dictionary<string, double>(StringComparer.Ordinal);
        var countByShip = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var shipNo in ShipCatalog.ShipNos)
        {
            weightByShip[shipNo] = 0d;
            countByShip[shipNo] = 0;
        }

        var totalWeight = 0d;
        foreach (var plate in plates)
        {
            totalWeight += plate.WeightTons;

            if (byStatus.ContainsKey(plate.Status))
            {
                byStatus[plate.Status]++;
            }

            if (countByShip.ContainsKey(plate.ShipNo))
            {
                countByShip[plate.ShipNo]++;
                weightByShip[plate.ShipNo] += plate.WeightTons;
            }
        }

        var byShip = new List<ShipStat>(ShipCatalog.ShipNos.Count);
        foreach (var shipNo in ShipCatalog.ShipNos)
        {
            byShip.Add(new ShipStat
            {
                ShipNo = shipNo,
                ShipName = ShipCatalog.GetName(shipNo),
                Count = countByShip[shipNo],
                WeightTons = Math.Round(weightByShip[shipNo], 3),
            });
        }

        return new YardKpi
        {
            DatasetSize = size,
            TotalPlates = plates.Count,
            TotalWeightTons = Math.Round(totalWeight, 3),
            TotalPiles = totalPiles,
            OccupiedPiles = occupiedPiles,
            PileOccupancyRate = totalPiles == 0 ? 0d : Math.Round(occupiedPiles * 100.0 / totalPiles, 1),
            ByStatus = byStatus,
            ByShip = byShip,
            TodayFlow = new TodayFlow
            {
                PreStockIn = byStatus[PlateStatuses.PendingInspect],
                Pretreated = byStatus[PlateStatuses.Pretreated],
                OutboundCutting = byStatus[PlateStatuses.ReservedWO],
                RemnantReturn = byStatus[PlateStatuses.Remnant],
            },
        };
    }
}