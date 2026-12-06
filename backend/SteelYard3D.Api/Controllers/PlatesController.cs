using Microsoft.AspNetCore.Mvc;
using SteelYard3D.Api.RequestModels;
using SteelYard3D.Api.ResponseModels;
using SteelYard3D.BLL;
using SteelYard3D.Entity;

namespace SteelYard3D.Api.Controllers;

/// <summary>钢板控制器：列表筛选与单板详情。</summary>
[ApiController]
[Route("api/plates")]
public class PlatesController : ControllerBase
{
    private readonly PlateSer _plateSer;

    public PlatesController(PlateSer plateSer)
    {
        _plateSer = plateSer;
    }

    /// <summary>GET /api/plates：按数据集规模与筛选条件返回钢板列表。</summary>
    [HttpGet]
    public ApiResult<IReadOnlyList<PlateRenderItemDto>> GetPlates([FromQuery] PlateQueryRequest request)
    {
        var plates = _plateSer.GetPlates(request.DatasetSize, request.ShipNo, request.Grade, request.Status);
        var items = plates.Select(ToRenderItem).ToList();
        return ApiResult<IReadOnlyList<PlateRenderItemDto>>.Ok(items, items.Count);
    }

    /// <summary>GET /api/plates/{plateId}：查询单板详情，未找到返回 404。</summary>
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

    private static PlateRenderItemDto ToRenderItem(Plate plate) => new()
    {
        PlateId = plate.PlateId,
        PlateNo = plate.PlateNo,
        ShipNo = plate.ShipNo,
        BlockNo = plate.BlockNo,
        Grade = plate.Grade,
        Status = plate.Status,
        PileId = plate.PileId,
        LayerIndex = plate.LayerIndex,
        LengthMm = plate.LengthMm,
        WidthMm = plate.WidthMm,
        ThicknessMm = plate.ThicknessMm,
        WeightTons = plate.WeightTons,
        PosX = plate.PosX,
        PosY = plate.PosY,
        PosZ = plate.PosZ,
    };

    private static PlateDetailDto ToDetail(Plate plate) => new()
    {
        PlateId = plate.PlateId,
        PlateNo = plate.PlateNo,
        ShipNo = plate.ShipNo,
        BlockNo = plate.BlockNo,
        Grade = plate.Grade,
        Status = plate.Status,
        PileId = plate.PileId,
        LayerIndex = plate.LayerIndex,
        LengthMm = plate.LengthMm,
        WidthMm = plate.WidthMm,
        ThicknessMm = plate.ThicknessMm,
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
    };
}