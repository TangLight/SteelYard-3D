using SteelYard3D.DAL;
using SteelYard3D.Entity;

namespace SteelYard3D.BLL;

/// <summary>
/// 钢板业务服务（公司 *Ser.cs 命名风格）：负责钢板列表筛选与单板详情查询。
/// </summary>
public class PlateSer
{
    private readonly IYardRepository _repository;

    public PlateSer(IYardRepository repository)
    {
        _repository = repository;
    }

    /// <summary>
    /// 按数据集规模（2000 / 10000）与筛选条件（空字符串表示忽略该条件）返回钢板列表。
    /// </summary>
    public IReadOnlyList<Plate> GetPlates(int datasetSize, string? shipNo, string? grade, string? status)
    {
        var size = YardSer.NormalizeDatasetSize(datasetSize);
        IEnumerable<Plate> query = _repository.GetPlates(size);

        if (!string.IsNullOrWhiteSpace(shipNo))
        {
            var shipNoValue = shipNo.Trim();
            query = query.Where(plate => plate.ShipNo == shipNoValue);
        }

        if (!string.IsNullOrWhiteSpace(grade))
        {
            var gradeValue = grade.Trim();
            query = query.Where(plate => plate.Grade == gradeValue);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var statusValue = status.Trim();
            query = query.Where(plate => plate.Status == statusValue);
        }

        return query.ToList();
    }

    /// <summary>按 plateId 查询单板详情，未找到返回 null。</summary>
    public Plate? GetPlateById(string? plateId) =>
        string.IsNullOrWhiteSpace(plateId) ? null : _repository.GetPlateById(plateId.Trim());
}