using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 堆场只读仓储契约：数据持久化在 SQLite，查询走内存缓存以保证 10000 张量级响应 &lt; 100ms。
/// </summary>
public interface IYardRepository
{
    /// <summary>SQLite 单文件库绝对路径。</summary>
    string DatabaseFilePath { get; }

    /// <summary>库中钢板总数（本演示为 10000）。</summary>
    int TotalPlateCount { get; }

    /// <summary>全部垛位（192 个，按跨间/列/行排序）。</summary>
    IReadOnlyList<Pile> GetPiles();

    /// <summary>按确定性序号取前 take 张钢板（datasetSize=2000 即取前 2000 张）。</summary>
    IReadOnlyList<Plate> GetPlates(int take);

    /// <summary>按 plateId 查询单张钢板，未找到返回 null。</summary>
    Plate? GetPlateById(string plateId);
}