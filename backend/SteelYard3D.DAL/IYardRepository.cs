using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 堆场仓储契约：屏蔽 DemoSqlite 与 SqlServer 两种数据源差异，供业务层统一调用。
/// </summary>
public interface IYardRepository
{
    /// <summary>DemoSqlite 或 SqlServer。</summary>
    string Provider { get; }

    /// <summary>SQLite 单文件库绝对路径（SqlServer 模式为空串）。</summary>
    string DatabaseFilePath { get; }

    /// <summary>是否允许移垛写回数据库。</summary>
    bool AllowWriteBack { get; }

    /// <summary>前端自动同步轮询间隔（秒）。</summary>
    int AutoSyncIntervalSeconds { get; }

    /// <summary>数据源摘要（含库名），用于前端徽章展示。</summary>
    string DatabaseSummary { get; }

    /// <summary>库中钢板总数。</summary>
    int TotalPlateCount { get; }

    /// <summary>全部垛位（按跨间/列/行排序）。</summary>
    IReadOnlyList<Pile> GetPiles();

    /// <summary>全部跨间定义。</summary>
    IReadOnlyList<Bay> GetBays();

    /// <summary>按确定性序号取前 take 张钢板。</summary>
    IReadOnlyList<Plate> GetPlates(int take);

    /// <summary>按查询条件（含 keyword 模糊检索）取钢板列表。</summary>
    IReadOnlyList<Plate> QueryPlates(PlateQueryFilter filter);

    /// <summary>按 plateId / uniqNo 查询单张钢板（含最近移动履历），未找到返回 null。</summary>
    Plate? GetPlateById(string plateId);

    /// <summary>查询指定钢板的最近 take 条移动履历。</summary>
    IReadOnlyList<MoveHistoryRecord> GetMoveHistory(string uniqNo, int take = 20);

    /// <summary>移垛写回（只读拦截 / 业务失败返回对应状态码与中文提示）。</summary>
    MovePlateOutcome MovePlate(MovePlateCommand command);

    /// <summary>同步版本信息（含 versionToken）。</summary>
    SyncVersionInfo GetSyncVersion();
}
