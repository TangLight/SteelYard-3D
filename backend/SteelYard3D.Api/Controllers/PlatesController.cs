using Microsoft.AspNetCore.Mvc;
using SteelYard3D.Api.RequestModels;
using SteelYard3D.Api.ResponseModels;
using SteelYard3D.BLL;
using SteelYard3D.Entity;

namespace SteelYard3D.Api.Controllers;

/// <summary>钢板控制器：列表筛选（含 keyword 模糊检索）、单板详情与移垛写回。</summary>
[ApiController]
[Route("api/plates")]
public class PlatesController : ControllerBase
{
    private readonly PlateSer _plateSer;

    public PlatesController(PlateSer plateSer)
    {
        _plateSer = plateSer;
    }

    /// <summary>GET /api/plates：按数据集规模与筛选条件返回钢板列表（支持 keyword 模糊检索 UniqNo / BatchNo / PatNo）。</summary>
    [HttpGet]
    public ApiResult<IReadOnlyList<PlateRenderItemDto>> GetPlates([FromQuery] PlateQueryRequest request)
    {
        var plates = _plateSer.GetPlates(new PlateQueryFilter
        {
            DatasetSize = request.DatasetSize,
            ShipNo = request.ShipNo,
            Grade = request.Grade,
            Status = request.Status,
            Keyword = request.Keyword,
        });
        var items = plates.Select(ToRenderItem).ToList();
        return ApiResult<IReadOnlyList<PlateRenderItemDto>>.Ok(items, items.Count);
    }

    /// <summary>GET /api/plates/{plateId}：查询单板详情（兼容 UniqNo / PlateId），未找到返回 404。</summary>
    [HttpGet("{plateId}")]
    public ActionResult<ApiResult<PlateDetailDto>> GetPlate(string plateId)
    {
        var plate = _plateSer.GetPlateById(plateId);
        if (plate is null)
        {
            return NotFound(ApiResult<PlateDetailDto>.Fail(404, "Plate not found"));
        }

        return Ok(ApiResult<PlateDetailDto>.Ok(ToDetail(plate)));
    }

    /// <summary>POST /api/plates/{plateId}/move：移垛写回；支持 targetPileId 反查或直接给定目标 BAY / AREA / LOCATION。</summary>
    [HttpPost("{plateId}/move")]
    public ActionResult<ApiResult<MovePlateResultDto>> MovePlate(string plateId, [FromBody] MovePlateRequestDto? request)
    {
        request ??= new MovePlateRequestDto();

        var toBay = request.ToBay?.Trim() ?? string.Empty;
        var toArea = request.ToArea?.Trim() ?? string.Empty;
        var toLocation = request.ToLocation?.Trim() ?? string.Empty;

        // targetPileId（BAY-AREA-LOCATION）优先补齐缺失的目标位置。
        if ((toBay.Length == 0 || toArea.Length == 0 || toLocation.Length == 0) && !string.IsNullOrWhiteSpace(request.TargetPileId))
        {
            var segments = request.TargetPileId!.Trim().Split('-');
            if (segments.Length >= 3)
            {
                toBay = segments[0].Trim();
                toArea = segments[1].Trim();
                toLocation = string.Join("-", segments.Skip(2)).Trim();
            }
        }

        var outcome = _plateSer.MovePlate(new MovePlateCommand
        {
            UniqNo = plateId ?? string.Empty,
            ToBay = toBay,
            ToArea = toArea,
            ToLocation = toLocation,
            OperatorId = request.OperatorId,
            OperatorName = request.OperatorName,
            Remark = request.Remark,
            IsPlanMove = request.IsPlanMove,
        });

        var body = new ApiResult<MovePlateResultDto>
        {
            Code = outcome.Code,
            Message = outcome.Message,
            Data = new MovePlateResultDto
            {
                Success = outcome.Success,
                Message = outcome.Message,
                UniqNo = outcome.UniqNo,
                FromPosition = outcome.FromPosition,
                ToPosition = outcome.ToPosition,
                ToLayer = outcome.ToLayer,
            },
        };

        // 业务失败 / 只读拦截按业务码返回 HTTP 状态码，前端据此区分业务拒绝与服务不可达。
        return outcome.Success ? Ok(body) : StatusCode(outcome.Code, body);
    }

    private static PlateRenderItemDto ToRenderItem(Plate plate) => new()
    {
        PlateId = plate.PlateId,
        PlateNo = plate.PlateNo,
        UniqNo = plate.UniqNo,
        PatNo = plate.PatNo,
        BatchNo = plate.BatchNo,
        ShipNo = plate.ShipNo,
        BlockNo = plate.BlockNo,
        Grade = plate.Grade,
        Clscd = plate.Clscd,
        Itqlt = plate.Itqlt,
        Status = plate.Status,
        RawStatus = plate.RawStatus,
        PlateType = plate.PlateType,
        IsUrgent = plate.IsUrgent,
        PileId = plate.PileId,
        Bay = plate.Bay,
        Area = plate.Area,
        Location = plate.Location,
        LayerIndex = plate.LayerIndex,
        LengthMm = plate.LengthMm,
        WidthMm = plate.WidthMm,
        ThicknessMm = plate.ThicknessMm,
        WeightKg = plate.WeightKg,
        WeightTons = plate.WeightTons,
        PosX = plate.PosX,
        PosY = plate.PosY,
        PosZ = plate.PosZ,
    };

    private static PlateDetailDto ToDetail(Plate plate) => new()
    {
        PlateId = plate.PlateId,
        PlateNo = plate.PlateNo,
        UniqNo = plate.UniqNo,
        PatNo = plate.PatNo,
        BatchNo = plate.BatchNo,
        ShipNo = plate.ShipNo,
        BlockNo = plate.BlockNo,
        Grade = plate.Grade,
        Clscd = plate.Clscd,
        Itqlt = plate.Itqlt,
        Status = plate.Status,
        RawStatus = plate.RawStatus,
        PlateType = plate.PlateType,
        IsUrgent = plate.IsUrgent,
        PileId = plate.PileId,
        Bay = plate.Bay,
        Area = plate.Area,
        Location = plate.Location,
        LayerIndex = plate.LayerIndex,
        LengthMm = plate.LengthMm,
        WidthMm = plate.WidthMm,
        ThicknessMm = plate.ThicknessMm,
        WeightKg = plate.WeightKg,
        WeightTons = plate.WeightTons,
        PosX = plate.PosX,
        PosY = plate.PosY,
        PosZ = plate.PosZ,
        HeatNo = plate.HeatNo,
        MillName = plate.MillName,
        StockInTime = plate.StockInTime,
        PretreatTime = plate.PretreatTime,
        WorkOrderNo = plate.WorkOrderNo,
        NextProcess = plate.NextProcess,
        InspectionCertNo = plate.InspectionCertNo,
        SurfaceGrade = plate.SurfaceGrade,
        NestId = plate.NestId,
        CuttingType = plate.CuttingType,
        CuttingStation = plate.CuttingStation,
        Flow = plate.Flow,
        CarNo = plate.CarNo,
        ProjectNo = plate.ProjectNo,
        SourceShip = plate.SourceShip,
        AssDsc = plate.AssDsc,
        YardName = plate.YardName,
        LayoutType = plate.LayoutType,
        IsStp = plate.IsStp,
        MoveDate = plate.MoveDate,
        MoveDatePlanTime = plate.MoveDatePlanTime,
        MoveDatePlanner = plate.MoveDatePlanner,
        InvRemark = plate.InvRemark,
        BomRemark = plate.BomRemark,
        IsAbnormal = plate.IsAbnormal,
        MoveHistory = plate.MoveHistory.Select(ToMoveHistoryItem).ToList(),
    };

    private static MoveHistoryItemDto ToMoveHistoryItem(MoveHistoryRecord record) => new()
    {
        Id = record.Id,
        UniqNo = record.UniqNo,
        OperateTime = record.OperateTime,
        MoveUser = record.MoveUser,
        ProgramType = record.ProgramType,
        FromBay = record.FromBay,
        FromArea = record.FromArea,
        FromLocation = record.FromLocation,
        FromLayer = record.FromLayer,
        ToBay = record.ToBay,
        ToArea = record.ToArea,
        ToLocation = record.ToLocation,
        ToLayer = record.ToLayer,
        Remark = record.Remark,
    };
}
