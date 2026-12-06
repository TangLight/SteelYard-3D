using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using SteelYard3D.Api.Controllers;
using SteelYard3D.Api.RequestModels;
using SteelYard3D.Api.ResponseModels;

namespace SteelYard3D.Tests;

/// <summary>接口出参契约测试：camelCase 键名、状态键名保持 PascalCase、404 结构。</summary>
[Collection("YardData")]
public class ApiContractTests
{
    private static readonly JsonSerializerOptions CamelCase = new(JsonSerializerDefaults.Web);

    private readonly YardRepositoryFixture _fixture;

    public ApiContractTests(YardRepositoryFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void GisZones_ReturnsGeoJsonFeatureCollection()
    {
        var controller = new YardController(_fixture.YardSer);
        var collection = controller.GetGisZones();

        Assert.Equal(5, collection.Features.Count);

        var json = JsonSerializer.Serialize(collection, CamelCase);
        Assert.Contains("\"type\":\"FeatureCollection\"", json);
        Assert.Contains("\"steel_yard\"", json);
        Assert.Contains("\"ZONE-QUAY-01\"", json);
        Assert.Contains("\"interactive\":true", json);

        foreach (var feature in collection.Features)
        {
            Assert.Equal("Feature", feature.Type);
            Assert.Equal("Polygon", feature.Geometry.Type);

            var ring = feature.Geometry.Coordinates[0];
            Assert.Equal(5, ring.Length);
            Assert.Equal(ring[0][0], ring[^1][0], 6);
            Assert.Equal(ring[0][1], ring[^1][1], 6);
        }
    }

    [Fact]
    public void PlatesEndpoint_ReturnsCamelCaseWithTotal()
    {
        var controller = new PlatesController(_fixture.PlateSer);
        var result = controller.GetPlates(new PlateQueryRequest { DatasetSize = 2000 });

        Assert.Equal(200, result.Code);
        Assert.Equal(2000, result.Total);
        Assert.Equal(2000, result.Data!.Count);

        var json = JsonSerializer.Serialize(result, CamelCase);
        Assert.Contains("\"code\":200", json);
        Assert.Contains("\"total\":2000", json);
        Assert.Contains("\"plateId\":\"PL-00001\"", json);
        Assert.DoesNotContain("\"message\"", json);
    }

    [Fact]
    public void PlateDetail_UnknownId_Returns404Contract()
    {
        var controller = new PlatesController(_fixture.PlateSer);
        var actionResult = controller.GetPlate("PL-99999");

        var notFound = Assert.IsType<NotFoundObjectResult>(actionResult.Result);
        var body = Assert.IsType<ApiResult<PlateDetailDto>>(notFound.Value);
        Assert.Equal(404, body.Code);
        Assert.Equal("Plate not found", body.Message);
        Assert.Null(body.Data);

        var json = JsonSerializer.Serialize(body, CamelCase);
        Assert.Contains("\"code\":404", json);
        Assert.Contains("\"message\":\"Plate not found\"", json);
        Assert.Contains("\"data\":null", json);
    }

    [Fact]
    public void PlateDetail_ExistingId_ReturnsDetail()
    {
        var controller = new PlatesController(_fixture.PlateSer);
        var actionResult = controller.GetPlate("PL-00001");

        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        var body = Assert.IsType<ApiResult<PlateDetailDto>>(ok.Value);
        Assert.Equal(200, body.Code);
        Assert.Equal("PL-00001", body.Data!.PlateId);
        Assert.EndsWith("P00001", body.Data.PlateNo);
        Assert.False(string.IsNullOrWhiteSpace(body.Data.PileId));
        Assert.False(string.IsNullOrWhiteSpace(body.Data.HeatNo));
    }

    [Fact]
    public void KpiEndpoint_KeepsPascalCaseStatusKeys()
    {
        var controller = new YardController(_fixture.YardSer);
        var kpi = controller.GetKpi(new DatasetSizeRequest { DatasetSize = 2000 }).Data!;

        Assert.Equal("16000TEU 集装箱船", kpi.ByShip[0].ShipName);
        Assert.Equal("H8001", kpi.ByShip[0].ShipNo);

        var json = JsonSerializer.Serialize(kpi, CamelCase);
        Assert.Contains("\"PendingInspect\":", json);
        Assert.Contains("\"InStock\":", json);
        Assert.Contains("\"Pretreated\":", json);
        Assert.Contains("\"ReservedWO\":", json);
        Assert.Contains("\"Remnant\":", json);
        Assert.Contains("\"pileOccupancyRate\":", json);
        Assert.Contains("\"shipName\":", json);
        Assert.Contains("\"datasetSize\":2000", json);
    }
}