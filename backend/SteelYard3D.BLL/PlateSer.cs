using SteelYard3D.DAL;
using SteelYard3D.Entity;

namespace SteelYard3D.BLL;

/// <summary>
/// 钢板业务服务（公司 *Ser.cs 命名风格）：负责钢板列表筛选、单板详情查询与移垛写回。
/// </summary>
public class PlateSer
{
    private readonly IYardRepository _repository;

    public PlateSer(IYardRepository repository)
    {
        _repository = repository;
    }

    /// <summary>按数据集规模（2000 / 10000）与筛选条件（空字符串表示忽略）返回钢板列表。</summary>
    public IReadOnlyList<Plate> GetPlates(int datasetSize, string? shipNo, string? grade, string? status) =>
        _repository.QueryPlates(new PlateQueryFilter
        {
            DatasetSize = datasetSize,
            ShipNo = shipNo,
            Grade = grade,
            Status = status,
        });

    /// <summary>按完整查询条件（含 keyword 模糊检索）返回钢板列表。</summary>
    public IReadOnlyList<Plate> GetPlates(PlateQueryFilter filter) => _repository.QueryPlates(filter);

    /// <summary>按 plateId / uniqNo 查询单板详情（含最近移动履历），未找到返回 null。</summary>
    public Plate? GetPlateById(string? plateId) =>
        string.IsNullOrWhiteSpace(plateId) ? null : _repository.GetPlateById(plateId.Trim());

    /// <summary>移垛写回（返回业务状态码与中文提示）。</summary>
    public MovePlateOutcome MovePlate(MovePlateCommand command) => _repository.MovePlate(command);
}
