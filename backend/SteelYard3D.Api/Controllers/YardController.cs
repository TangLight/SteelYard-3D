using Microsoft.AspNetCore.Mvc;
using SteelYard3D.Api.RequestModels;
using SteelYard3D.Api.ResponseModels;
using SteelYard3D.BLL;
using SteelYard3D.Entity;

namespace SteelYard3D.Api.Controllers;

/// <summary>堆场控制器：GIS 分区、跨间 / 垛位、KPI 汇总与数据库同步版本。</summary>
[ApiController]
[Route("api/yard")]
public class YardController : ControllerBase
{
    private readonly YardSer _yardSer;

    public YardController(YardSer yardSer)
    {
        _yardSer = yardSer;
    }

    /// <summary>GET /api/yard/gis-zones：直接返回 GeoJSON FeatureCollection（5 个船厂分区）。</summary>
    [HttpGet("gis-zones")]
    public GisFeatureCollection GetGisZones()
    {
        var features = new List<GisZoneFeature>();
        foreach (var zone in _yardSer.GetGisZones())
        {
            features.Add(new GisZoneFeature
            {
                Properties = new GisZoneProperties
                {
                    ZoneId = zone.ZoneId,
                    Name = zone.Name,
                    Category = zone.Category,
                    Height = zone.Height,
                    Interactive = zone.Interactive,
                    Description = zone.Description,
                },
                Geometry = new GisPolygonGeometry
                {
                    // 外环按 [MinX,MinZ] → [MaxX,MinZ] → [MaxX,MaxZ] → [MinX,MaxZ] → 闭合
                    Coordinates = new[]
                    {
                        new[]
                        {
                            new[] { zone.MinX, zone.MinZ },
                            new[] { zone.MaxX, zone.MinZ },
                            new[] { zone.MaxX, zone.MaxZ },
                            new[] { zone.MinX, zone.MaxZ },
                            new[] { zone.MinX, zone.MinZ },
                        },
                    },
                },
            });
        }

        return new GisFeatureCollection { Features = features };
    }

    /// <summary>GET /api/yard/bays：返回全部跨间及其垛位（含原表位置字段与当前叠放层数）。</summary>
    [HttpGet("bays")]
    public ApiResult<IReadOnlyList<BayDto>> GetBays([FromQuery] DatasetSizeRequest request)
    {
        var bays = _yardSer.GetBays(request.DatasetSize).Select(ToBayDto).ToList();
        return ApiResult<IReadOnlyList<BayDto>>.Ok(bays);
    }

    /// <summary>GET /api/yard/kpi：返回当前数据集规模下的堆场 KPI。</summary>
    [HttpGet("kpi")]
    public ApiResult<YardKpiDto> GetKpi([FromQuery] DatasetSizeRequest request)
    {
        var kpi = _yardSer.GetKpi(request.DatasetSize);
        return ApiResult<YardKpiDto>.Ok(ToKpiDto(kpi));
    }

    /// <summary>GET /api/yard/sync-version：轻量轮询数据源能力与数据库版本令牌。</summary>
    [HttpGet("sync-version")]
    public ApiResult<SyncVersionDto> GetSyncVersion()
    {
        var info = _yardSer.GetSyncVersion();
        return ApiResult<SyncVersionDto>.Ok(new SyncVersionDto
        {
            Provider = info.Provider,
            AllowWriteBack = info.AllowWriteBack,
            AutoSyncIntervalSeconds = info.AutoSyncIntervalSeconds,
            DatabaseSummary = info.DatabaseSummary,
            VersionToken = info.VersionToken,
            PlateCount = info.PlateCount,
            ServerTime = info.ServerTime,
        });
    }

    private static BayDto ToBayDto(SteelYard3D.BLL.Models.BayView bay) => new()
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
        Piles = bay.Piles.Select(pile => new PileDto
        {
            PileId = pile.PileId,
            BayId = pile.BayId,
            Bay = pile.Bay,
            Area = pile.Area,
            Location = pile.Location,
            LayoutType = pile.LayoutType,
            YardName = pile.YardName,
            Row = pile.Row,
            Col = pile.Col,
            CenterX = pile.CenterX,
            CenterZ = pile.CenterZ,
            MaxLayers = pile.MaxLayers,
            CurrentLayers = pile.CurrentLayers,
        }).ToList(),
    };

    private static YardKpiDto ToKpiDto(SteelYard3D.BLL.Models.YardKpi kpi) => new()
    {
        DatasetSize = kpi.DatasetSize,
        TotalPlates = kpi.TotalPlates,
        TotalWeightTons = kpi.TotalWeightTons,
        TotalPiles = kpi.TotalPiles,
        OccupiedPiles = kpi.OccupiedPiles,
        PileOccupancyRate = kpi.PileOccupancyRate,
        ByStatus = new PlateStatusCounts
        {
            PendingInspect = kpi.ByStatus[PlateStatuses.PendingInspect],
            InStock = kpi.ByStatus[PlateStatuses.InStock],
            Pretreated = kpi.ByStatus[PlateStatuses.Pretreated],
            ReservedWO = kpi.ByStatus[PlateStatuses.ReservedWO],
            Remnant = kpi.ByStatus[PlateStatuses.Remnant],
        },
        ByShip = kpi.ByShip.Select(ship => new ShipSummaryDto
        {
            ShipNo = ship.ShipNo,
            ShipName = ship.ShipName,
            Count = ship.Count,
            WeightTons = ship.WeightTons,
        }).ToList(),
        TodayFlow = new TodayFlowDto
        {
            PreStockIn = kpi.TodayFlow.PreStockIn,
            Pretreated = kpi.TodayFlow.Pretreated,
            OutboundCutting = kpi.TodayFlow.OutboundCutting,
            RemnantReturn = kpi.TodayFlow.RemnantReturn,
        },
    };
}
