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

    /// <summary>钢板堆场分区编号（其包围范围随真实跨间动态计算）。</summary>
    public const string SteelYardZoneId = "ZONE-YARD-A";

    private const double PlateHalfLengthM = 6.0;
    private const double PlateHalfWidthM = 1.6;
    private const double ZonePaddingM = 4.0;

    private readonly IYardRepository _repository;

    public YardSer(IYardRepository repository)
    {
        _repository = repository;
    }

    /// <summary>数据集规模归一化：仅支持 2000 / 10000；小于 5000 视为 2000，否则视为 10000。</summary>
    public static int NormalizeDatasetSize(int datasetSize) =>
        datasetSize >= 5000 ? FullDatasetSize : SmallDatasetSize;

    /// <summary>数据源摘要（含库名），用于前端徽章展示。</summary>
    public string DatabaseSummary => _repository.DatabaseSummary;

    /// <summary>同步版本信息（versionToken 随入库/出库/移垛变化）。</summary>
    public SyncVersionInfo GetSyncVersion() => _repository.GetSyncVersion();

    /// <summary>GIS 分区台账；其中钢板堆场分区的包围范围按真实跨间动态包裹。</summary>
    public IReadOnlyList<GisZone> GetGisZones()
    {
        var piles = _repository.GetPiles();
        if (piles.Count == 0)
        {
            return YardCatalog.GisZones;
        }

        var minX = double.MaxValue;
        var maxX = double.MinValue;
        var minZ = double.MaxValue;
        var maxZ = double.MinValue;
        foreach (var pile in piles)
        {
            minX = Math.Min(minX, pile.CenterX);
            maxX = Math.Max(maxX, pile.CenterX);
            minZ = Math.Min(minZ, pile.CenterZ);
            maxZ = Math.Max(maxZ, pile.CenterZ);
        }

        var zones = new List<GisZone>(YardCatalog.GisZones.Count);
        foreach (var zone in YardCatalog.GisZones)
        {
            if (!string.Equals(zone.ZoneId, SteelYardZoneId, StringComparison.Ordinal))
            {
                zones.Add(zone);
                continue;
            }

            zones.Add(new GisZone
            {
                ZoneId = zone.ZoneId,
                Name = zone.Name,
                Category = zone.Category,
                Height = zone.Height,
                Interactive = zone.Interactive,
                Description = zone.Description,
                MinX = Math.Floor(minX - PlateHalfLengthM - ZonePaddingM),
                MaxX = Math.Ceiling(maxX + PlateHalfLengthM + ZonePaddingM),
                MinZ = Math.Floor(minZ - PlateHalfWidthM - ZonePaddingM),
                MaxZ = Math.Ceiling(maxZ + PlateHalfWidthM + ZonePaddingM),
            });
        }

        return zones;
    }

    /// <summary>按数据集规模构建全部跨间及其垛位（currentLayers 反映实际叠放层数）。</summary>
    public IReadOnlyList<BayView> GetBays(int datasetSize)
    {
        var size = NormalizeDatasetSize(datasetSize);
        var plates = _repository.GetPlates(size);

        // 每个垛位在当前数据集下的最大层号即实际叠放层数
        var layersByPile = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var plate in plates)
        {
            if (!layersByPile.TryGetValue(plate.PileId, out var layers) || plate.LayerIndex > layers)
            {
                layersByPile[plate.PileId] = plate.LayerIndex;
            }
        }

        var piles = _repository.GetPiles();
        var bays = new List<BayView>();
        foreach (var bay in _repository.GetBays())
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
                    Bay = pile.Bay,
                    Area = pile.Area,
                    Location = pile.Location,
                    LayoutType = pile.LayoutType,
                    YardName = pile.YardName ?? bay.YardName,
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
                YardName = bay.YardName,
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
        var orderedShipKeys = new List<string>();
        if (!string.Equals(_repository.Provider, YardDatabaseOptions.SqlServerProvider, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var shipNo in ShipCatalog.ShipNos)
            {
                weightByShip[shipNo] = 0d;
                countByShip[shipNo] = 0;
                orderedShipKeys.Add(shipNo);
            }
        }

        var totalWeight = 0d;
        foreach (var plate in plates)
        {
            totalWeight += plate.WeightTons;

            if (byStatus.ContainsKey(plate.Status))
            {
                byStatus[plate.Status]++;
            }

            var shipKey = string.IsNullOrWhiteSpace(plate.ShipNo) ? "未指定" : plate.ShipNo;
            if (!countByShip.ContainsKey(shipKey))
            {
                countByShip[shipKey] = 0;
                weightByShip[shipKey] = 0d;
                orderedShipKeys.Add(shipKey);
            }

            countByShip[shipKey]++;
            weightByShip[shipKey] += plate.WeightTons;
        }

        if (string.Equals(_repository.Provider, YardDatabaseOptions.SqlServerProvider, StringComparison.OrdinalIgnoreCase))
        {
            orderedShipKeys.Sort(StringComparer.Ordinal);
        }

        var byShip = new List<ShipStat>(orderedShipKeys.Count);
        foreach (var shipNo in orderedShipKeys)
        {
            var knownName = ShipCatalog.ShipNos.Contains(shipNo) ? ShipCatalog.GetName(shipNo) : shipNo;
            byShip.Add(new ShipStat
            {
                ShipNo = shipNo,
                ShipName = knownName,
                Count = countByShip[shipNo],
                WeightTons = Math.Round(weightByShip[shipNo], 3),
            });
        }

        return new YardKpi
        {
            DatasetSize = plates.Count,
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
