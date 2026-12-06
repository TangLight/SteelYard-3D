using System.Text;
using Microsoft.Data.SqlClient;
using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 可配置多库 SQL Server 仓储实现（三库双向联动）。
/// - 库名与连接串全部来自配置：库名清洗后动态拼接，严禁硬编码；
/// - SteelBOM / ASS_Basic 连接串留空时复用主库连接串做同实例跨库查询，查询前用 sys.databases 探测库是否存在，缺失时优雅降级；
/// - 读取一律 SELECT * + 列名安全读取（SqlColumnMap），个别扩展列缺失不抛异常；
/// - 移垛优先调用官方存储过程 dbo.Proc_PlateMove，缺过程时降级为 ADO.NET 事务更新。
/// </summary>
public sealed class SqlServerYardRepository : IYardRepository
{
    private readonly YardDatabaseOptions _options;
    private readonly object _sync = new();
    private List<Pile>? _piles;
    private List<Bay>? _bays;
    private Dictionary<string, Pile>? _pileLookup;
    private bool? _procAvailable;
    private bool? _bomDatabaseAvailable;
    private bool? _assDatabaseAvailable;

    public SqlServerYardRepository(YardDatabaseOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>启动期连通性探测：连接串可用时返回 true，用于 Provider=SqlServer 失败时降级 DemoSqlite。</summary>
    public static bool CanConnect(YardDatabaseOptions options)
    {
        if (options is null || string.IsNullOrWhiteSpace(options.SteelManagementConnection))
        {
            return false;
        }

        try
        {
            using var connection = new SqlConnection(options.SteelManagementConnection);
            connection.Open();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public string Provider => YardDatabaseOptions.SqlServerProvider;

    public string DatabaseFilePath => string.Empty;

    public bool AllowWriteBack => _options.AllowWriteBack;

    public int AutoSyncIntervalSeconds => _options.AutoSyncIntervalSeconds;

    public string DatabaseSummary =>
        "SqlServer 实时库 · " + _options.DatabaseSummary + (_options.AllowWriteBack ? " · 允许写回" : " · 只读");

    public int TotalPlateCount
    {
        get
        {
            EnsureLoaded();

            try
            {
                using var connection = OpenManagement();
                var columns = ProbeColumns(connection, SteelInvTable);
                var parameters = new List<SqlParameter>();
                var predicate = BuildInStockPredicate(columns, parameters);

                using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM " + SteelInvTable + " INV WHERE " + predicate;
                foreach (var parameter in parameters)
                {
                    command.Parameters.Add(parameter);
                }

                return Convert.ToInt32(command.ExecuteScalar());
            }
            catch (SqlException)
            {
                return 0;
            }
        }
    }

    public IReadOnlyList<Pile> GetPiles()
    {
        EnsureLoaded();
        return _piles!;
    }

    public IReadOnlyList<Bay> GetBays()
    {
        EnsureLoaded();
        return _bays!;
    }

    public IReadOnlyList<Plate> GetPlates(int take) => QueryPlates(new PlateQueryFilter { DatasetSize = int.MaxValue });

    public IReadOnlyList<Plate> QueryPlates(PlateQueryFilter filter)
    {
        EnsureLoaded();

        // SqlServer 模式忽略 2000 截断；显式筛选参数（shipNo / grade / status / keyword）均走全量实时查询。
        var plates = FetchPlates(filter, exactUniqNo: null);
        AssignHeights(plates);
        return plates;
    }

    public Plate? GetPlateById(string plateId)
    {
        if (string.IsNullOrWhiteSpace(plateId))
        {
            return null;
        }

        EnsureLoaded();
        var key = plateId.Trim();
        var matched = FetchPlates(new PlateQueryFilter { DatasetSize = int.MaxValue }, exactUniqNo: key);
        var plate = matched.FirstOrDefault();
        if (plate is null)
        {
            return null;
        }

        // 拉取同一堆位全部在库钢板以按真实层序累加精确的 PosY
        var samePilePlates = FetchPilePlates(plate.Bay, plate.Area, plate.Location);
        var targetInPile = samePilePlates.FirstOrDefault(item => string.Equals(item.UniqNo, plate.UniqNo, StringComparison.OrdinalIgnoreCase));
        if (targetInPile is not null)
        {
            AssignHeights(samePilePlates);
            plate = targetInPile;
        }
        else
        {
            AssignHeights(matched);
        }

        EnrichDetail(plate);
        plate.MoveHistory = GetMoveHistory(plate.UniqNo, 20).ToList();
        return plate;
    }

    public IReadOnlyList<MoveHistoryRecord> GetMoveHistory(string uniqNo, int take = 20)
    {
        if (string.IsNullOrWhiteSpace(uniqNo))
        {
            return Array.Empty<MoveHistoryRecord>();
        }

        var records = new List<MoveHistoryRecord>();
        try
        {
            using var connection = OpenManagement();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT TOP (@take) * FROM " + HistoryTable + " WHERE UniqNo = @uniqNo ORDER BY OperateTime DESC, ID DESC";
            command.Parameters.AddWithValue("@take", Math.Max(1, take));
            command.Parameters.AddWithValue("@uniqNo", uniqNo.Trim());
            using var reader = command.ExecuteReader();
            var map = SqlColumnMap.FromReader(reader);
            while (reader.Read())
            {
                var row = new SqlRow(reader, map);
                records.Add(new MoveHistoryRecord
                {
                    Id = row.Str("ID"),
                    UniqNo = row.Str("UniqNo"),
                    OperateTime = FormatDate(row.Date("OperateTime")),
                    MoveUser = FirstNonEmpty(row.Str("MoveUser"), row.Str("MoveUserID")),
                    ProgramType = row.Str("ProgramType"),
                    FromBay = row.Str("FromBay"),
                    FromArea = row.Str("FromArea"),
                    FromLocation = row.Str("FromLocation"),
                    FromLayer = row.Int("FromLayer"),
                    ToBay = row.Str("ToBay"),
                    ToArea = row.Str("ToArea"),
                    ToLocation = row.Str("ToLocation"),
                    ToLayer = row.Int("ToLayer"),
                    Remark = row.Str("RMDSC"),
                });
            }
        }
        catch (SqlException)
        {
            // 履历表不可用时保持为空，不阻断详情查询
        }

        return records;
    }

    public MovePlateOutcome MovePlate(MovePlateCommand command)
    {
        if (command is null || string.IsNullOrWhiteSpace(command.UniqNo))
        {
            return MovePlateOutcome.Fail(400, "移垛参数缺失：uniqNo 不能为空。");
        }

        if (string.IsNullOrWhiteSpace(command.ToBay) || string.IsNullOrWhiteSpace(command.ToArea) || string.IsNullOrWhiteSpace(command.ToLocation))
        {
            return MovePlateOutcome.Fail(400, "移垛参数缺失：目标 BAY / AREA / LOCATION 不能为空。", command.UniqNo, string.Empty, command.ToPileId);
        }

        if (!_options.AllowWriteBack)
        {
            return MovePlateOutcome.Fail(403, "当前为只读模式（AllowWriteBack=false），已拦截移垛写回。", command.UniqNo, string.Empty, command.ToPileId);
        }

        try
        {
            var current = ReadCurrentPosition(command.UniqNo.Trim());
            if (current is null)
            {
                return MovePlateOutcome.Fail(404, "未找到钢板 " + command.UniqNo + "。", command.UniqNo, string.Empty, command.ToPileId);
            }

            var fromPosition = current.Value.Bay + "-" + current.Value.Area + "-" + current.Value.Location;
            var toPosition = command.ToPileId;
            if (string.Equals(fromPosition, toPosition, StringComparison.Ordinal))
            {
                return MovePlateOutcome.Fail(409, "源位置与目标位置相同，无需移垛。", command.UniqNo, fromPosition, toPosition);
            }

            if (_options.UseProcPlateMove && ProcExists())
            {
                return CallProcPlateMove(command, fromPosition, toPosition);
            }

            return FallbackMove(command, fromPosition, toPosition);
        }
        catch (Exception ex)
        {
            return MovePlateOutcome.Fail(500, "移垛写回失败：" + ex.Message, command.UniqNo, string.Empty, command.ToPileId);
        }
    }

    public SyncVersionInfo GetSyncVersion()
    {
        EnsureLoaded();
        var count = 0;
        var lastMove = string.Empty;
        var hash = "0";
        try
        {
            using var connection = OpenManagement();
            var columns = ProbeColumns(connection, SteelInvTable);
            var parameters = new List<SqlParameter>();
            var predicate = BuildInStockPredicate(columns, parameters);
            var hasPosition = columns.HasColumn("BAY") && columns.HasColumn("AREA") && columns.HasColumn("LOCATION") && columns.HasColumn("LAYER");
            var hashExpr = hasPosition
                ? "ISNULL(CONVERT(NVARCHAR(20), CHECKSUM_AGG(BINARY_CHECKSUM(INV.UniqNo, INV.BAY, INV.AREA, INV.LOCATION, INV.LAYER))), '0')"
                : "'0'";
            var moveExpr = columns.HasColumn("MoveDate") ? "ISNULL(CONVERT(NVARCHAR(30), MAX(INV.MoveDate), 121), '')" : "''";

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) AS c, " + moveExpr + " AS lastMove, " + hashExpr + " AS h FROM " + SteelInvTable + " INV WHERE " + predicate;
            foreach (var parameter in parameters)
            {
                command.Parameters.Add(parameter);
            }

            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                count = Convert.ToInt32(reader.GetValue(0));
                lastMove = Convert.ToString(reader.GetValue(1)) ?? string.Empty;
                hash = Convert.ToString(reader.GetValue(2)) ?? "0";
            }
        }
        catch (SqlException)
        {
            // 数据库不可用时返回降级信息，不抛异常
        }

        return new SyncVersionInfo
        {
            Provider = Provider,
            AllowWriteBack = _options.AllowWriteBack,
            AutoSyncIntervalSeconds = _options.AutoSyncIntervalSeconds,
            DatabaseSummary = DatabaseSummary,
            VersionToken = count + "|" + lastMove + "|" + hash,
            PlateCount = count,
            ServerTime = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
        };
    }

    private string LayoutTable => Qualify(_options.SteelManagementName, "Layout");

    private string SteelInvTable => Qualify(_options.SteelManagementName, "SteelINV");

    private string HistoryTable => Qualify(_options.SteelManagementName, "HistoryMove");

    private string BomTable(string table) => _options.SteelBomSharesManagementConnection ? Qualify(_options.SteelBomName, table) : Qualify(null, table);

    private string AssTable(string table) => _options.AssBasicSharesManagementConnection ? Qualify(_options.AssBasicName, table) : Qualify(null, table);

    private static string Qualify(string? database, string table) => SqlIdentifierSanitizer.Qualified(database, table);

    private SqlConnection OpenManagement()
    {
        var connection = new SqlConnection(_options.SteelManagementConnection);
        connection.Open();
        return connection;
    }

    /// <summary>
    /// 同实例跨库前用 sys.databases 探测目标库是否存在；不存在则跳过该库查询，优雅降级仅查 SteelManagement 主表。
    /// 独立连接串（分实例）时无需探测，直接使用自身连接。
    /// </summary>
    private bool DatabaseAvailable(bool sharesManagementConnection, string databaseName, ref bool? cache)
    {
        if (!sharesManagementConnection)
        {
            return true;
        }

        if (cache is bool cached)
        {
            return cached;
        }

        try
        {
            using var connection = OpenManagement();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sys.databases WHERE name = @name";
            command.Parameters.AddWithValue("@name", databaseName);
            cache = Convert.ToInt32(command.ExecuteScalar()) > 0;
        }
        catch (SqlException)
        {
            cache = false;
        }

        return cache.Value;
    }

    private bool BomDatabaseAvailable() =>
        DatabaseAvailable(_options.SteelBomSharesManagementConnection, _options.SteelBomName, ref _bomDatabaseAvailable);

    private bool AssDatabaseAvailable() =>
        DatabaseAvailable(_options.AssBasicSharesManagementConnection, _options.AssBasicName, ref _assDatabaseAvailable);

    private void EnsureLoaded()
    {
        lock (_sync)
        {
            if (_piles is not null)
            {
                return;
            }

            var cells = new List<YardLayoutCell>();
            string? yardName;
            using (var connection = OpenManagement())
            {
                cells.AddRange(LoadLayoutCells(connection));
                cells.AddRange(LoadInventoryCells(connection));
                yardName = TryLoadSingleYardName();
            }

            var bays = YardLayoutArranger.ArrangeBays(cells).ToList();
            var piles = YardLayoutArranger.Arrange(cells, bays).ToList();
            if (!string.IsNullOrWhiteSpace(yardName))
            {
                foreach (var bay in bays)
                {
                    bay.YardName ??= yardName;
                }

                foreach (var pile in piles)
                {
                    pile.YardName ??= yardName;
                }
            }

            var lookup = new Dictionary<string, Pile>(StringComparer.Ordinal);
            foreach (var pile in piles)
            {
                lookup[pile.PileId] = pile;
            }

            _bays = bays;
            _piles = piles;
            _pileLookup = lookup;
        }
    }

    private List<YardLayoutCell> LoadLayoutCells(SqlConnection connection)
    {
        var cells = new List<YardLayoutCell>();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM " + LayoutTable;
            using var reader = command.ExecuteReader();
            var map = SqlColumnMap.FromReader(reader);
            while (reader.Read())
            {
                var row = new SqlRow(reader, map);
                if (map.HasColumn("IsValid") && row.Bool("IsValid") == false)
                {
                    continue;
                }

                cells.Add(new YardLayoutCell(row.Str("BAY"), row.Str("Area"), row.Str("Location"), row.StrOrNull("Type"), null));
            }
        }
        catch (SqlException)
        {
            // Layout 表不可用时仅依赖 SteelINV 实际存在的位置
        }

        return cells;
    }

    private List<YardLayoutCell> LoadInventoryCells(SqlConnection connection)
    {
        var cells = new List<YardLayoutCell>();
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT DISTINCT BAY, AREA, LOCATION FROM " + SteelInvTable +
                " WHERE ISNULL(LTRIM(RTRIM(BAY)), '') <> '' AND ISNULL(LTRIM(RTRIM(LOCATION)), '') <> ''";
            using var reader = command.ExecuteReader();
            var map = SqlColumnMap.FromReader(reader);
            while (reader.Read())
            {
                var row = new SqlRow(reader, map);
                cells.Add(new YardLayoutCell(row.Str("BAY"), row.Str("AREA"), row.Str("LOCATION"), null, null));
            }
        }
        catch (SqlException)
        {
            // SteelINV 表不可用时不补充位置
        }

        return cells;
    }

    private string? TryLoadSingleYardName()
    {
        if (!AssDatabaseAvailable())
        {
            return null;
        }

        try
        {
            using var connection = new SqlConnection(_options.AssBasicConnection);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT TOP 2 Name FROM " + AssTable("Yard");
            var names = new List<string>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!reader.IsDBNull(0))
                {
                    names.Add(Convert.ToString(reader.GetValue(0)) ?? string.Empty);
                }
            }

            return names.Count == 1 ? names[0] : null;
        }
        catch (SqlException)
        {
            return null;
        }
    }

    private List<Plate> FetchPlates(PlateQueryFilter filter, string? exactUniqNo)
    {
        var plates = new List<Plate>();
        using var connection = OpenManagement();
        var columns = ProbeColumns(connection, SteelInvTable);

        var parameters = new List<SqlParameter>();
        var where = new StringBuilder(BuildInStockPredicate(columns, parameters));

        if (exactUniqNo is not null && columns.HasColumn("UniqNo"))
        {
            where.Append(" AND INV.UniqNo = @exactUniqNo");
            parameters.Add(new SqlParameter("@exactUniqNo", exactUniqNo));
        }
        else if (!string.IsNullOrWhiteSpace(filter.ShipNo) && columns.HasColumn("ShipNo"))
        {
            where.Append(" AND INV.ShipNo = @shipNo");
            parameters.Add(new SqlParameter("@shipNo", filter.ShipNo!.Trim()));
        }

        if (exactUniqNo is null && !string.IsNullOrWhiteSpace(filter.Keyword))
        {
            var keyword = filter.Keyword!.Trim();
            var clauses = new List<string>();
            if (columns.HasColumn("UniqNo"))
            {
                clauses.Add("INV.UniqNo LIKE @kw");
            }

            if (columns.HasColumn("BatchNo"))
            {
                clauses.Add("INV.BatchNo LIKE @kw");
            }

            if (columns.HasColumn("PatNo"))
            {
                clauses.Add("INV.PatNo LIKE @kw");
            }

            if (clauses.Count > 0)
            {
                where.Append(" AND (" + string.Join(" OR ", clauses) + ")");
                parameters.Add(new SqlParameter("@kw", "%" + keyword + "%"));
            }
        }

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM " + SteelInvTable + " INV WHERE " + where;
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        using var reader = command.ExecuteReader();
        var map = SqlColumnMap.FromReader(reader);
        while (reader.Read())
        {
            plates.Add(MapPlate(new SqlRow(reader, map)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Grade))
        {
            var grade = filter.Grade!.Trim();
            plates = plates.Where(plate => string.Equals(plate.Grade, grade, StringComparison.Ordinal)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            var status = filter.Status!.Trim();
            plates = plates.Where(plate => string.Equals(plate.Status, status, StringComparison.Ordinal)).ToList();
        }

        return plates;
    }

    private List<Plate> FetchPilePlates(string bay, string area, string location)
    {
        var plates = new List<Plate>();
        try
        {
            using var connection = OpenManagement();
            var columns = ProbeColumns(connection, SteelInvTable);
            if (!columns.HasColumn("BAY") || !columns.HasColumn("AREA") || !columns.HasColumn("LOCATION"))
            {
                return plates;
            }

            var parameters = new List<SqlParameter>();
            var where = new StringBuilder(BuildInStockPredicate(columns, parameters));
            where.Append(" AND LTRIM(RTRIM(INV.BAY)) = @bay AND LTRIM(RTRIM(INV.AREA)) = @area AND LTRIM(RTRIM(INV.LOCATION)) = @loc");
            parameters.Add(new SqlParameter("@bay", bay));
            parameters.Add(new SqlParameter("@area", area));
            parameters.Add(new SqlParameter("@loc", location));

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM " + SteelInvTable + " INV WHERE " + where;
            foreach (var parameter in parameters)
            {
                command.Parameters.Add(parameter);
            }

            using var reader = command.ExecuteReader();
            var map = SqlColumnMap.FromReader(reader);
            while (reader.Read())
            {
                plates.Add(MapPlate(new SqlRow(reader, map)));
            }
        }
        catch (SqlException)
        {
            // 降级为单板高度计算
        }

        return plates;
    }

    private Plate MapPlate(SqlRow row)
    {
        var lengthMm = row.Int("Length");
        var widthMm = row.Int("Width");
        var thicknessMm = row.Int("Thickness");
        var weightKg = row.Dbl("Weight");
        if (weightKg <= 0)
        {
            weightKg = Math.Round(StackMath.ComputeWeightTons(lengthMm, widthMm, thicknessMm) * 1000.0, 3);
        }

        var bay = row.Str("BAY");
        var area = row.Str("AREA");
        var location = row.Str("LOCATION");
        var pileId = bay + "-" + area + "-" + location;
        var uniqNo = row.Str("UniqNo");
        var clscd = row.Str("CLSCD");
        var itqlt = row.Str("ITQLT");
        var plateType = row.StrOrNull("PlateType");
        var rawStatus = row.Str("Status");
        var workOrderNo = row.StrOrNull("WONo");
        var reservedByRmchk = row.Bool("RMCHK") == true;
        var isUrgent = row.Bool("IsUrgentPlate") == true || reservedByRmchk;
        var isQualified = row.Bool("IsQualified");

        var status = PlateStatusMapper.Map(plateType, rawStatus, workOrderNo, isUrgent, isQualified, reservedByRmchk);

        var pile = _pileLookup is not null && _pileLookup.TryGetValue(pileId, out var found) ? found : null;

        return new Plate
        {
            Seq = 0,
            PlateId = uniqNo,
            PlateNo = uniqNo,
            UniqNo = uniqNo,
            PatNo = row.Str("PatNo"),
            BatchNo = row.Str("BatchNo"),
            ShipNo = row.Str("ShipNo"),
            SourceShip = row.Str("SourceShip"),
            BlockNo = row.Str("BlockNo"),
            Clscd = clscd,
            Itqlt = itqlt,
            Grade = PlateStatusMapper.CombineGrade(clscd, itqlt),
            Status = status,
            RawStatus = rawStatus,
            PlateType = plateType,
            IsUrgent = isUrgent,
            IsQualified = isQualified,
            IsAbnormal = row.Bool("IsAbnormal") == true,
            PileId = pileId,
            Bay = bay,
            Area = area,
            Location = location,
            LayerIndex = row.Int("LAYER"),
            LengthMm = lengthMm,
            WidthMm = widthMm,
            ThicknessMm = thicknessMm,
            WeightKg = weightKg,
            WeightTons = Math.Round(weightKg / 1000.0, 3),
            PosX = pile?.CenterX ?? 0,
            PosY = StackMath.BaseY,
            PosZ = pile?.CenterZ ?? 0,
            HeatNo = row.Str("HeatNo"),
            MillName = row.Str("Supplier"),
            StockInTime = FormatDate(row.Date("OperateTime")),
            WorkOrderNo = workOrderNo,
            CuttingStation = row.StrOrNull("Cutting_Station"),
            NextProcess = FirstNonEmpty(row.Str("INVRMDSC"), row.Str("RMDSC")),
            InspectionCertNo = row.Str("CertNo"),
            SurfaceGrade = isQualified == true ? "合格" : "未质检",
            CarNo = row.StrOrNull("CarNo"),
            YardName = pile?.YardName,
            LayoutType = pile?.LayoutType,
            IsStp = row.StrOrNull("ISSTP"),
            MoveDate = FormatDateNullable(row.Date("MoveDate")),
            MoveDatePlanTime = FormatDateNullable(row.Date("MoveDatePlanTime")),
            MoveDatePlanner = row.StrOrNull("MoveDatePlanner"),
            InvRemark = row.StrOrNull("INVRMDSC"),
        };
    }

    private void EnrichDetail(Plate plate)
    {
        // 取材物量库：套料信息；基础信息库：工程号 + 分段描述。
        // 同实例跨库先用 sys.databases 探测，缺失时优雅降级仅查 SteelManagement 主表。
        if (!BomDatabaseAvailable())
        {
            // SteelBOM 库不存在：跳过取材信息查询。
        }
        else
        try
        {
            using var connection = new SqlConnection(_options.SteelBomConnection);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM " + BomTable("SteelMaterials") + " WHERE UniqNo = @uniqNo";
            command.Parameters.AddWithValue("@uniqNo", plate.UniqNo);
            using var reader = command.ExecuteReader();
            var map = SqlColumnMap.FromReader(reader);
            if (reader.Read())
            {
                var row = new SqlRow(reader, map);
                plate.WorkOrderNo = FirstNonEmpty(row.Str("WONo"), plate.WorkOrderNo);
                plate.NestId = row.StrOrNull("NestID");
                plate.CuttingType = row.StrOrNull("CuttingType");
                plate.Flow = row.StrOrNull("Flow");
                plate.BomRemark = row.StrOrNull("RMDSC");
                plate.Status = PlateStatusMapper.Map(plate.PlateType, plate.RawStatus, plate.WorkOrderNo, plate.IsUrgent, plate.IsQualified, plate.IsUrgent);
            }
        }
        catch (SqlException)
        {
            // 取材库不可用时优雅降级
        }

        if (!AssDatabaseAvailable())
        {
            // ASS_Basic 库不存在：跳过基础信息查询。
        }
        else
        try
        {
            using var connection = new SqlConnection(_options.AssBasicConnection);
            connection.Open();
            using (var project = connection.CreateCommand())
            {
                project.CommandText = "SELECT TOP 1 ProjectNo FROM " + AssTable("ProjectInfo") + " WHERE ShipNo = @shipNo";
                project.Parameters.AddWithValue("@shipNo", plate.ShipNo);
                plate.ProjectNo = Convert.ToString(project.ExecuteScalar());
            }

            using (var assembly = connection.CreateCommand())
            {
                assembly.CommandText = "SELECT TOP 1 AssDSC FROM " + AssTable("AssemblyInfo") + " WHERE AssName = @assName";
                assembly.Parameters.AddWithValue("@assName", plate.BlockNo);
                plate.AssDsc = Convert.ToString(assembly.ExecuteScalar());
            }
        }
        catch (SqlException)
        {
            // 基础信息库不可用时优雅降级
        }
    }

    private (string Bay, string Area, string Location, int Layer)? ReadCurrentPosition(string uniqNo)
    {
        using var connection = OpenManagement();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TOP 1 BAY, AREA, LOCATION, LAYER FROM " + SteelInvTable + " WHERE UniqNo = @uniqNo";
        command.Parameters.AddWithValue("@uniqNo", uniqNo);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return (
            reader.IsDBNull(0) ? string.Empty : reader.GetValue(0).ToString()!.Trim(),
            reader.IsDBNull(1) ? string.Empty : reader.GetValue(1).ToString()!.Trim(),
            reader.IsDBNull(2) ? string.Empty : reader.GetValue(2).ToString()!.Trim(),
            reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3)));
    }

    private bool ProcExists()
    {
        if (_procAvailable is bool cached)
        {
            return cached;
        }

        try
        {
            var dbPrefix = string.IsNullOrWhiteSpace(SqlIdentifierSanitizer.Sanitize(_options.SteelManagementName))
                ? string.Empty
                : SqlIdentifierSanitizer.Quote(_options.SteelManagementName) + ".";
            using var connection = OpenManagement();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM " + dbPrefix + "sys.procedures WHERE name = N'Proc_PlateMove'";
            _procAvailable = Convert.ToInt32(command.ExecuteScalar()) > 0;
        }
        catch (SqlException)
        {
            _procAvailable = false;
        }

        return _procAvailable.Value;
    }

    private MovePlateOutcome CallProcPlateMove(MovePlateCommand command, string fromPosition, string toPosition)
    {
        var procName = Qualify(_options.SteelManagementName, "Proc_PlateMove");
        using var connection = OpenManagement();
        using var sql = connection.CreateCommand();
        sql.CommandText =
            "DECLARE @return NVARCHAR(100); " +
            "EXEC @return = " + procName + " @uniqNos, @bay, @area, @loc, @userID, @userName, @des, @IsStep, @IsPlan; " +
            "SELECT @return;";
        sql.Parameters.AddWithValue("@uniqNos", command.UniqNo);
        sql.Parameters.AddWithValue("@bay", command.ToBay);
        sql.Parameters.AddWithValue("@area", command.ToArea);
        sql.Parameters.AddWithValue("@loc", command.ToLocation);
        sql.Parameters.AddWithValue("@userID", (object?)command.OperatorId ?? DBNull.Value);
        sql.Parameters.AddWithValue("@userName", (object?)command.OperatorName ?? DBNull.Value);
        sql.Parameters.AddWithValue("@des", (object?)command.Remark ?? DBNull.Value);
        sql.Parameters.AddWithValue("@IsStep", 0);
        sql.Parameters.AddWithValue("@IsPlan", command.IsPlanMove ? 1 : 0);

        var result = Convert.ToString(sql.ExecuteScalar())?.Trim() ?? string.Empty;
        return result switch
        {
            "0" => MovePlateOutcome.Ok(command.UniqNo, fromPosition, toPosition, 0, "移垛成功（存储过程）：" + command.UniqNo + " " + fromPosition + " -> " + toPosition + "。"),
            "1" => MovePlateOutcome.Fail(404, "存储过程返回 1：获取源钢板信息失败。", command.UniqNo, fromPosition, toPosition),
            "2" => MovePlateOutcome.Fail(409, "存储过程返回 2：源位置与目标位置相同。", command.UniqNo, fromPosition, toPosition),
            "3" => MovePlateOutcome.Fail(500, "存储过程返回 3：更新钢板位置信息失败。", command.UniqNo, fromPosition, toPosition),
            "4" => MovePlateOutcome.Fail(500, "存储过程返回 4：生成移动历史失败。", command.UniqNo, fromPosition, toPosition),
            "5" => MovePlateOutcome.Fail(500, "存储过程返回 5：清空钢板目标位置信息失败。", command.UniqNo, fromPosition, toPosition),
            _ => MovePlateOutcome.Fail(500, "存储过程返回未知结果：" + result + "。", command.UniqNo, fromPosition, toPosition),
        };
    }

    private MovePlateOutcome FallbackMove(MovePlateCommand command, string fromPosition, string toPosition)
    {
        using var connection = OpenManagement();
        using var transaction = connection.BeginTransaction();

        // 1. 锁定并读取源板当前位置与层号
        var current = ReadCurrentPositionWithin(command.UniqNo.Trim(), connection, transaction);
        if (current is null)
        {
            transaction.Rollback();
            return MovePlateOutcome.Fail(404, "未找到钢板 " + command.UniqNo + "。", command.UniqNo, fromPosition, toPosition);
        }

        // 2. 源堆位 LAYER > fromLayer 的钢板层号整体减 1
        Execute(connection, transaction,
            "UPDATE " + SteelInvTable + " SET LAYER = LAYER - 1 WHERE BAY = @bay AND AREA = @area AND LOCATION = @loc AND LAYER > @layer",
            ("@bay", current.Value.Bay), ("@area", current.Value.Area), ("@loc", current.Value.Location), ("@layer", current.Value.Layer));

        // 3. 目标层号 = ISNULL(MAX(LAYER), 0) + 1
        var toLayer = Convert.ToInt32(Scalar(connection, transaction,
            "SELECT ISNULL(MAX(LAYER), 0) + 1 FROM " + SteelInvTable + " WHERE BAY = @bay AND AREA = @area AND LOCATION = @loc",
            ("@bay", command.ToBay), ("@area", command.ToArea), ("@loc", command.ToLocation)));

        // 4. 更新源板的新库位与层号
        Execute(connection, transaction,
            "UPDATE " + SteelInvTable + " SET BAY = @bay, AREA = @area, LOCATION = @loc, LAYER = @layer, MoveDate = GETDATE() WHERE UniqNo = @uniq",
            ("@bay", command.ToBay), ("@area", command.ToArea), ("@loc", command.ToLocation), ("@layer", toLayer), ("@uniq", command.UniqNo));

        // 5. 写入一条完整移动履历（兼容含 ID Guid 主键与自增主键两种 HistoryMove 表结构）
        var hasHistoryId = HasColumnWithin(connection, transaction, HistoryTable, "ID");
        if (hasHistoryId)
        {
            Execute(connection, transaction,
                "INSERT INTO " + HistoryTable + " (ID, UniqNo, OperateTime, MoveUser, ProgramType, FromBay, FromArea, FromLocation, FromLayer, " +
                "ToBay, ToArea, ToLocation, ToLayer, RMDSC) VALUES " +
                "(@id, @uniq, GETDATE(), @user, @program, @fb, @fa, @fl, @flayer, @tb, @ta, @tl, @tlayer, @remark)",
                ("@id", Guid.NewGuid()), ("@uniq", command.UniqNo), ("@user", command.OperatorName ?? "SteelYard-3D"), ("@program", "SteelYard-3D"),
                ("@fb", current.Value.Bay), ("@fa", current.Value.Area), ("@fl", current.Value.Location), ("@flayer", current.Value.Layer),
                ("@tb", command.ToBay), ("@ta", command.ToArea), ("@tl", command.ToLocation), ("@tlayer", toLayer), ("@remark", command.Remark ?? string.Empty));
        }
        else
        {
            Execute(connection, transaction,
                "INSERT INTO " + HistoryTable + " (UniqNo, OperateTime, MoveUser, ProgramType, FromBay, FromArea, FromLocation, FromLayer, " +
                "ToBay, ToArea, ToLocation, ToLayer, RMDSC) VALUES " +
                "(@uniq, GETDATE(), @user, @program, @fb, @fa, @fl, @flayer, @tb, @ta, @tl, @tlayer, @remark)",
                ("@uniq", command.UniqNo), ("@user", command.OperatorName ?? "SteelYard-3D"), ("@program", "SteelYard-3D"),
                ("@fb", current.Value.Bay), ("@fa", current.Value.Area), ("@fl", current.Value.Location), ("@flayer", current.Value.Layer),
                ("@tb", command.ToBay), ("@ta", command.ToArea), ("@tl", command.ToLocation), ("@tlayer", toLayer), ("@remark", command.Remark ?? string.Empty));
        }

        transaction.Commit();
        return MovePlateOutcome.Ok(command.UniqNo, fromPosition, toPosition, toLayer,
            "移垛成功（事务降级）：" + command.UniqNo + " " + fromPosition + " -> " + toPosition + " 第 " + toLayer + " 层。");
    }

    private (string Bay, string Area, string Location, int Layer)? ReadCurrentPositionWithin(string uniqNo, SqlConnection connection, SqlTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT TOP 1 BAY, AREA, LOCATION, LAYER FROM " + SteelInvTable + " WITH (UPDLOCK, ROWLOCK) WHERE UniqNo = @uniqNo";
        command.Parameters.AddWithValue("@uniqNo", uniqNo);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return (
            reader.IsDBNull(0) ? string.Empty : reader.GetValue(0).ToString()!.Trim(),
            reader.IsDBNull(1) ? string.Empty : reader.GetValue(1).ToString()!.Trim(),
            reader.IsDBNull(2) ? string.Empty : reader.GetValue(2).ToString()!.Trim(),
            reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3)));
    }

    private static SqlColumnMap ProbeColumns(SqlConnection connection, string qualifiedTable)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT TOP 0 * FROM " + qualifiedTable;
        using var reader = command.ExecuteReader();
        return SqlColumnMap.FromReader(reader);
    }

    private static bool HasColumnWithin(SqlConnection connection, SqlTransaction transaction, string qualifiedTable, string columnName)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT TOP 0 * FROM " + qualifiedTable;
        using var reader = command.ExecuteReader();
        return SqlColumnMap.FromReader(reader).HasColumn(columnName);
    }

    private string BuildInStockPredicate(SqlColumnMap columns, List<SqlParameter> parameters)
    {
        var builder = new StringBuilder();

        if (_options.RequireIsValid && columns.HasColumn("IsValid"))
        {
            Append(builder, "ISNULL(INV.IsValid, 1) = 1");
        }

        if (columns.HasColumn("BAY"))
        {
            Append(builder, "ISNULL(LTRIM(RTRIM(INV.BAY)), '') <> ''");
        }

        if (columns.HasColumn("LOCATION"))
        {
            Append(builder, "ISNULL(LTRIM(RTRIM(INV.LOCATION)), '') <> ''");
        }

        if (columns.HasColumn("Status") && _options.ExcludedStatuses.Count > 0)
        {
            var names = new List<string>(_options.ExcludedStatuses.Count);
            for (var index = 0; index < _options.ExcludedStatuses.Count; index++)
            {
                var name = "@excludedStatus" + index;
                names.Add(name);
                parameters.Add(new SqlParameter(name, _options.ExcludedStatuses[index]));
            }

            Append(builder, "ISNULL(LTRIM(RTRIM(INV.Status)), '') NOT IN (" + string.Join(", ", names) + ")");
        }

        return builder.Length == 0 ? "1 = 1" : builder.ToString();
    }

    private static void Append(StringBuilder builder, string clause)
    {
        if (builder.Length > 0)
        {
            builder.Append(" AND ");
        }

        builder.Append(clause);
    }

    private void AssignHeights(IReadOnlyList<Plate> plates)
    {
        foreach (var group in plates.GroupBy(plate => plate.PileId, StringComparer.Ordinal))
        {
            var ordered = group.OrderBy(plate => plate.LayerIndex).ThenBy(plate => plate.UniqNo, StringComparer.Ordinal).ToList();
            var topY = StackMath.BaseY;
            foreach (var plate in ordered)
            {
                var thicknessM = plate.ThicknessMm / 1000.0;
                plate.PosY = Math.Round(topY + thicknessM / 2.0, 4);
                topY = topY + thicknessM + StackMath.GapY;
            }
        }
    }

    private static void Execute(SqlConnection connection, SqlTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        command.ExecuteNonQuery();
    }

    private static object? Scalar(SqlConnection connection, SqlTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command.ExecuteScalar();
    }

    private static string FirstNonEmpty(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) ? first! : second ?? string.Empty;

    private static string FormatDate(DateTime? value) => value?.ToString("yyyy-MM-ddTHH:mm:ss") ?? string.Empty;

    private static string? FormatDateNullable(DateTime? value) => value?.ToString("yyyy-MM-ddTHH:mm:ss");
}
