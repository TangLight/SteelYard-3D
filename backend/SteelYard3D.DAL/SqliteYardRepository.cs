using Microsoft.Data.Sqlite;
using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// SQLite + 内存缓存仓储实现。
/// 构造时保证数据库已初始化，并把 192 个垛位与 10000 张钢板一次性加载进内存，
/// 后续查询全部走内存（10⁴ 量级响应远低于 100ms）；移垛写回则在 SQLite 事务内完成并刷新内存快照。
/// </summary>
public sealed class SqliteYardRepository : IYardRepository
{
    private const string PlateSelectSql =
        "SELECT seq, plate_id, plate_no, uniq_no, pat_no, batch_no, ship_no, source_ship, block_no, clscd, itqlt, grade, " +
        "status, raw_status, plate_type, is_urgent, is_qualified, is_abnormal, pile_id, bay, area, location, layer_index, " +
        "length_mm, width_mm, thickness_mm, weight_kg, weight_tons, pos_x, pos_y, pos_z, heat_no, mill_name, stock_in_time, " +
        "pretreat_time, work_order_no, nest_id, cutting_type, cutting_station, flow, next_process, inspection_cert_no, surface_grade, " +
        "car_no, project_no, ass_dsc, yard_name, layout_type, is_stp, move_date, move_date_plan_time, move_date_planner, inv_remark, bom_remark " +
        "FROM plates ORDER BY seq";

    private readonly object _sync = new();
    private readonly YardDatabaseOptions _options;
    private readonly IReadOnlyList<Pile> _piles;
    private readonly Dictionary<string, Pile> _pilesByPileId;
    private readonly List<Plate> _plates;
    private readonly Dictionary<string, Plate> _platesById;

    public SqliteYardRepository(string dbFilePath)
        : this(dbFilePath, new YardDatabaseOptions())
    {
    }

    public SqliteYardRepository(string dbFilePath, YardDatabaseOptions options)
    {
        _options = options ?? new YardDatabaseOptions();
        DatabaseFilePath = Path.GetFullPath(dbFilePath);
        YardDbInitializer.EnsureInitialized(DatabaseFilePath);

        using var connection = new SqliteConnection(YardDbInitializer.BuildConnectionString(DatabaseFilePath));
        connection.Open();
        _piles = LoadPiles(connection);
        _pilesByPileId = _piles.ToDictionary(pile => pile.PileId, StringComparer.Ordinal);
        _plates = LoadPlates(connection);
        _platesById = BuildPlateIndex(_plates);
    }

    public string Provider => YardDatabaseOptions.DemoProvider;

    public string DatabaseFilePath { get; }

    public bool AllowWriteBack => _options.AllowWriteBack;

    public int AutoSyncIntervalSeconds => _options.AutoSyncIntervalSeconds;

    public string DatabaseSummary =>
        "DemoSqlite 本地演示库 · " + Path.GetFileName(DatabaseFilePath) + " · 钢板 " + TotalPlateCount + " 张";

    public int TotalPlateCount
    {
        get
        {
            lock (_sync)
            {
                return _plates.Count;
            }
        }
    }

    public IReadOnlyList<Pile> GetPiles() => _piles;

    public IReadOnlyList<Bay> GetBays() => YardCatalog.Bays;

    public IReadOnlyList<Plate> GetPlates(int take)
    {
        if (take <= 0)
        {
            return Array.Empty<Plate>();
        }

        lock (_sync)
        {
            return take >= _plates.Count ? _plates.ToList() : _plates.GetRange(0, take);
        }
    }

    public IReadOnlyList<Plate> QueryPlates(PlateQueryFilter filter)
    {
        var size = filter.DatasetSize >= 5000 ? PlateSeedGenerator.TotalPlates : YardSerSizes.Small;

        lock (_sync)
        {
            var take = Math.Min(size, _plates.Count);
            IEnumerable<Plate> query = _plates.Take(take);

            if (!string.IsNullOrWhiteSpace(filter.ShipNo))
            {
                var value = filter.ShipNo.Trim();
                query = query.Where(plate => string.Equals(plate.ShipNo, value, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(filter.Grade))
            {
                var value = filter.Grade.Trim();
                query = query.Where(plate => string.Equals(plate.Grade, value, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(filter.Status))
            {
                var value = filter.Status.Trim();
                query = query.Where(plate => string.Equals(plate.Status, value, StringComparison.Ordinal));
            }

            if (!string.IsNullOrWhiteSpace(filter.Keyword))
            {
                var value = filter.Keyword.Trim();
                query = query.Where(plate => Matches(plate.UniqNo, value) || Matches(plate.BatchNo, value) || Matches(plate.PatNo, value));
            }

            return query.ToList();
        }
    }

    public Plate? GetPlateById(string plateId)
    {
        if (string.IsNullOrWhiteSpace(plateId))
        {
            return null;
        }

        var key = plateId.Trim();
        lock (_sync)
        {
            if (!_platesById.TryGetValue(key, out var plate))
            {
                return null;
            }

            plate.MoveHistory = GetMoveHistoryInternal(plate.UniqNo, 20).ToList();
            return plate;
        }
    }

    public IReadOnlyList<MoveHistoryRecord> GetMoveHistory(string uniqNo, int take = 20)
    {
        lock (_sync)
        {
            return GetMoveHistoryInternal(uniqNo, take);
        }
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

        lock (_sync)
        {
            var plate = GetPlateByIdInternal(command.UniqNo);
            if (plate is null)
            {
                return MovePlateOutcome.Fail(404, "未找到钢板 " + command.UniqNo + "。", command.UniqNo, string.Empty, command.ToPileId);
            }

            var fromPosition = plate.PileId;
            var toPosition = command.ToPileId;

            if (string.Equals(fromPosition, toPosition, StringComparison.Ordinal))
            {
                return MovePlateOutcome.Fail(409, "源位置与目标位置相同，无需移垛。", plate.PlateId, fromPosition, toPosition);
            }

            if (!_pilesByPileId.ContainsKey(toPosition))
            {
                return MovePlateOutcome.Fail(400, "目标垛位不存在：" + toPosition + "。", plate.PlateId, fromPosition, toPosition);
            }

            try
            {
                var outcome = ExecuteMove(plate, command);
                Reload();
                return outcome;
            }
            catch (Exception ex)
            {
                return MovePlateOutcome.Fail(500, "移垛写回失败：" + ex.Message, plate.PlateId, fromPosition, toPosition);
            }
        }
    }

    public SyncVersionInfo GetSyncVersion()
    {
        lock (_sync)
        {
            return new SyncVersionInfo
            {
                Provider = Provider,
                AllowWriteBack = _options.AllowWriteBack,
                AutoSyncIntervalSeconds = _options.AutoSyncIntervalSeconds,
                DatabaseSummary = DatabaseSummary,
                VersionToken = ComputeVersionToken(),
                PlateCount = _plates.Count,
                ServerTime = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"),
            };
        }
    }

    private MovePlateOutcome ExecuteMove(Plate plate, MovePlateCommand command)
    {
        var fromBay = plate.Bay;
        var fromArea = plate.Area;
        var fromLocation = plate.Location;
        var fromLayer = plate.LayerIndex;
        var fromPosition = plate.PileId;
        var toPosition = command.ToPileId;
        var operatorName = string.IsNullOrWhiteSpace(command.OperatorName) ? "SteelYard-3D 操作员" : command.OperatorName!.Trim();
        var remark = command.Remark ?? string.Empty;

        using var connection = new SqliteConnection(YardDbInitializer.BuildConnectionString(DatabaseFilePath));
        connection.Open();
        using var transaction = connection.BeginTransaction();

        // 1. 锁定并读取源板当前位置与层号
        var current = ReadPosition(connection, transaction, command.UniqNo);
        if (current is null)
        {
            transaction.Rollback();
            return MovePlateOutcome.Fail(404, "未找到钢板 " + command.UniqNo + "。", command.UniqNo, fromPosition, toPosition);
        }

        // 2. 源堆位 LAYER > fromLayer 的钢板层号整体减 1
        Execute(connection, transaction,
            "UPDATE plates SET layer_index = layer_index - 1 WHERE bay = $bay AND area = $area AND location = $location AND layer_index > $layer",
            ("$bay", current.Value.Bay), ("$area", current.Value.Area), ("$location", current.Value.Location), ("$layer", current.Value.Layer));

        // 3. 目标层号 = ISNULL(MAX(LAYER), 0) + 1
        var toLayer = Convert.ToInt32(Scalar(connection, transaction,
            "SELECT IFNULL(MAX(layer_index), 0) + 1 FROM plates WHERE bay = $bay AND area = $area AND location = $location",
            ("$bay", command.ToBay), ("$area", command.ToArea), ("$location", command.ToLocation)));

        // 4. 更新源板的新库位与层号
        Execute(connection, transaction,
            "UPDATE plates SET bay = $bay, area = $area, location = $location, pile_id = $pile, layer_index = $layer, move_date = $moveDate WHERE uniq_no = $uniq",
            ("$bay", command.ToBay), ("$area", command.ToArea), ("$location", command.ToLocation), ("$pile", toPosition),
            ("$layer", toLayer), ("$moveDate", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")), ("$uniq", command.UniqNo));

        // 5. 写入一条完整移动履历（ProgramType = SteelYard-3D）
        Execute(connection, transaction,
            "INSERT INTO history_move (uniq_no, operate_time, move_user, program_type, from_bay, from_area, from_location, from_layer, " +
            "to_bay, to_area, to_location, to_layer, remark) " +
            "VALUES ($uniq, $time, $user, $program, $fb, $fa, $fl, $flayer, $tb, $ta, $tl, $tlayer, $remark)",
            ("$uniq", command.UniqNo), ("$time", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")), ("$user", operatorName),
            ("$program", "SteelYard-3D"), ("$fb", current.Value.Bay), ("$fa", current.Value.Area), ("$fl", current.Value.Location),
            ("$flayer", current.Value.Layer), ("$tb", command.ToBay), ("$ta", command.ToArea), ("$tl", command.ToLocation),
            ("$tlayer", toLayer), ("$remark", remark));

        // 6. 重算源垛与目标垛的层号与高度（消除源垛抽层空洞、刷新目标垛叠高）
        var fromPile = _pilesByPileId[current.Value.PileId];
        var toPile = _pilesByPileId[toPosition];
        RecomputePile(connection, transaction, current.Value.Bay, current.Value.Area, current.Value.Location, fromPile.CenterX, fromPile.CenterZ);
        RecomputePile(connection, transaction, command.ToBay, command.ToArea, command.ToLocation, toPile.CenterX, toPile.CenterZ);

        transaction.Commit();

        return MovePlateOutcome.Ok(command.UniqNo, fromPosition, toPosition, toLayer,
            "移垛成功：" + command.UniqNo + " " + fromPosition + " -> " + toPosition + " 第 " + toLayer + " 层。");
    }

    private static void RecomputePile(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string bay,
        string area,
        string location,
        double centerX,
        double centerZ)
    {
        var rows = new List<(long Seq, int Thickness)>();
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText =
                "SELECT seq, thickness_mm FROM plates WHERE bay = $bay AND area = $area AND location = $location ORDER BY layer_index, seq";
            select.Parameters.AddWithValue("$bay", bay);
            select.Parameters.AddWithValue("$area", area);
            select.Parameters.AddWithValue("$location", location);
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                rows.Add((reader.GetInt64(0), reader.GetInt32(1)));
            }
        }

        var topY = StackMath.BaseY;
        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = "UPDATE plates SET layer_index = $layer, pos_x = $x, pos_y = $y, pos_z = $z WHERE seq = $seq";
        var layer = update.Parameters.Add("$layer", SqliteType.Integer);
        var x = update.Parameters.Add("$x", SqliteType.Real);
        var y = update.Parameters.Add("$y", SqliteType.Real);
        var z = update.Parameters.Add("$z", SqliteType.Real);
        var seq = update.Parameters.Add("$seq", SqliteType.Integer);

        for (var index = 0; index < rows.Count; index++)
        {
            var thicknessM = rows[index].Thickness / 1000.0;
            layer.Value = index + 1;
            x.Value = centerX;
            y.Value = Math.Round(topY + thicknessM / 2.0, 4);
            z.Value = centerZ;
            seq.Value = rows[index].Seq;
            update.ExecuteNonQuery();
            topY = topY + thicknessM + StackMath.GapY;
        }
    }

    private static (string Bay, string Area, string Location, int Layer, string PileId)? ReadPosition(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string uniqNo)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT bay, area, location, layer_index, pile_id FROM plates WHERE uniq_no = $uniq";
        command.Parameters.AddWithValue("$uniq", uniqNo);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetString(4));
    }

    private void Reload()
    {
        using var connection = new SqliteConnection(YardDbInitializer.BuildConnectionString(DatabaseFilePath));
        connection.Open();
        var plates = LoadPlates(connection);
        _plates.Clear();
        _plates.AddRange(plates);
        _platesById.Clear();
        foreach (var pair in BuildPlateIndex(_plates))
        {
            _platesById[pair.Key] = pair.Value;
        }
    }

    private IReadOnlyList<MoveHistoryRecord> GetMoveHistoryInternal(string uniqNo, int take)
    {
        if (string.IsNullOrWhiteSpace(uniqNo))
        {
            return Array.Empty<MoveHistoryRecord>();
        }

        using var connection = new SqliteConnection(YardDbInitializer.BuildConnectionString(DatabaseFilePath));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, uniq_no, operate_time, move_user, program_type, from_bay, from_area, from_location, from_layer, " +
            "to_bay, to_area, to_location, to_layer, remark FROM history_move WHERE uniq_no = $uniq " +
            "ORDER BY operate_time DESC, id DESC LIMIT $take";
        command.Parameters.AddWithValue("$uniq", uniqNo);
        command.Parameters.AddWithValue("$take", Math.Max(1, take));

        var records = new List<MoveHistoryRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            records.Add(new MoveHistoryRecord
            {
                Id = Convert.ToString(reader.GetInt64(0)) ?? string.Empty,
                UniqNo = reader.GetString(1),
                OperateTime = reader.GetString(2),
                MoveUser = reader.GetString(3),
                ProgramType = reader.GetString(4),
                FromBay = reader.GetString(5),
                FromArea = reader.GetString(6),
                FromLocation = reader.GetString(7),
                FromLayer = reader.GetInt32(8),
                ToBay = reader.GetString(9),
                ToArea = reader.GetString(10),
                ToLocation = reader.GetString(11),
                ToLayer = reader.GetInt32(12),
                Remark = reader.GetString(13),
            });
        }

        return records;
    }

    private Plate? GetPlateByIdInternal(string plateId) =>
        !string.IsNullOrEmpty(plateId) && _platesById.TryGetValue(plateId, out var plate) ? plate : null;

    private string ComputeVersionToken()
    {
        long count;
        var lastMove = string.Empty;
        using (var connection = new SqliteConnection(YardDbInitializer.BuildConnectionString(DatabaseFilePath)))
        {
            connection.Open();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*), IFNULL(MAX(move_date), '') FROM plates";
                using var reader = command.ExecuteReader();
                reader.Read();
                count = reader.GetInt64(0);
                lastMove = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT IFNULL(MAX(operate_time), '') FROM history_move";
                var historyMax = Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
                if (string.CompareOrdinal(historyMax, lastMove) > 0)
                {
                    lastMove = historyMax;
                }
            }
        }

        var hash = FnvOffset;
        foreach (var plate in _plates)
        {
            hash = FnvStep(hash, plate.PlateId);
            hash = FnvStep(hash, plate.PileId);
            hash = FnvStep(hash, plate.LayerIndex.ToString());
        }

        return count + "|" + lastMove + "|" + hash.ToString("X16");
    }

    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private static ulong FnvStep(ulong hash, string value)
    {
        unchecked
        {
            foreach (var ch in value)
            {
                hash ^= ch;
                hash *= FnvPrime;
            }

            return hash;
        }
    }

    private static bool Matches(string? source, string value) =>
        !string.IsNullOrEmpty(source) && source.Contains(value, StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, Plate> BuildPlateIndex(IEnumerable<Plate> plates)
    {
        var index = new Dictionary<string, Plate>(StringComparer.Ordinal);
        foreach (var plate in plates)
        {
            index[plate.PlateId] = plate;
            if (!string.IsNullOrEmpty(plate.UniqNo))
            {
                index[plate.UniqNo] = plate;
            }
        }

        return index;
    }

    private static List<Pile> LoadPiles(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT pile_id, bay_id, bay, area, location, row_no, col_no, center_x, center_z, max_layers, layout_type, yard_name " +
            "FROM piles ORDER BY bay_id, col_no, row_no";

        var piles = new List<Pile>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            piles.Add(new Pile
            {
                PileId = reader.GetString(0),
                BayId = reader.GetString(1),
                Bay = reader.GetString(2),
                Area = reader.GetString(3),
                Location = reader.GetString(4),
                Row = reader.GetInt32(5),
                Col = reader.GetInt32(6),
                CenterX = reader.GetDouble(7),
                CenterZ = reader.GetDouble(8),
                MaxLayers = reader.GetInt32(9),
                LayoutType = reader.IsDBNull(10) ? null : reader.GetString(10),
                YardName = reader.IsDBNull(11) ? null : reader.GetString(11),
            });
        }

        return piles;
    }

    private static List<Plate> LoadPlates(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = PlateSelectSql;

        var plates = new List<Plate>(PlateSeedGenerator.TotalPlates);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            plates.Add(ReadPlate(reader));
        }

        return plates;
    }

    private static Plate ReadPlate(SqliteDataReader reader) => new()
    {
        Seq = reader.GetInt32(0),
        PlateId = reader.GetString(1),
        PlateNo = reader.GetString(2),
        UniqNo = reader.GetString(3),
        PatNo = reader.GetString(4),
        BatchNo = reader.GetString(5),
        ShipNo = reader.GetString(6),
        SourceShip = reader.GetString(7),
        BlockNo = reader.GetString(8),
        Clscd = reader.GetString(9),
        Itqlt = reader.GetString(10),
        Grade = reader.GetString(11),
        Status = reader.GetString(12),
        RawStatus = reader.GetString(13),
        PlateType = reader.IsDBNull(14) ? null : reader.GetString(14),
        IsUrgent = reader.GetInt32(15) != 0,
        IsQualified = reader.IsDBNull(16) ? null : reader.GetInt32(16) != 0,
        IsAbnormal = reader.GetInt32(17) != 0,
        PileId = reader.GetString(18),
        Bay = reader.GetString(19),
        Area = reader.GetString(20),
        Location = reader.GetString(21),
        LayerIndex = reader.GetInt32(22),
        LengthMm = reader.GetInt32(23),
        WidthMm = reader.GetInt32(24),
        ThicknessMm = reader.GetInt32(25),
        WeightKg = reader.GetDouble(26),
        WeightTons = reader.GetDouble(27),
        PosX = reader.GetDouble(28),
        PosY = reader.GetDouble(29),
        PosZ = reader.GetDouble(30),
        HeatNo = reader.GetString(31),
        MillName = reader.GetString(32),
        StockInTime = reader.GetString(33),
        PretreatTime = reader.IsDBNull(34) ? null : reader.GetString(34),
        WorkOrderNo = reader.IsDBNull(35) ? null : reader.GetString(35),
        NestId = reader.IsDBNull(36) ? null : reader.GetString(36),
        CuttingType = reader.IsDBNull(37) ? null : reader.GetString(37),
        CuttingStation = reader.IsDBNull(38) ? null : reader.GetString(38),
        Flow = reader.IsDBNull(39) ? null : reader.GetString(39),
        NextProcess = reader.GetString(40),
        InspectionCertNo = reader.GetString(41),
        SurfaceGrade = reader.GetString(42),
        CarNo = reader.IsDBNull(43) ? null : reader.GetString(43),
        ProjectNo = reader.IsDBNull(44) ? null : reader.GetString(44),
        AssDsc = reader.IsDBNull(45) ? null : reader.GetString(45),
        YardName = reader.IsDBNull(46) ? null : reader.GetString(46),
        LayoutType = reader.IsDBNull(47) ? null : reader.GetString(47),
        IsStp = reader.IsDBNull(48) ? null : reader.GetString(48),
        MoveDate = reader.IsDBNull(49) ? null : reader.GetString(49),
        MoveDatePlanTime = reader.IsDBNull(50) ? null : reader.GetString(50),
        MoveDatePlanner = reader.IsDBNull(51) ? null : reader.GetString(51),
        InvRemark = reader.IsDBNull(52) ? null : reader.GetString(52),
        BomRemark = reader.IsDBNull(53) ? null : reader.GetString(53),
    };

    private static void Execute(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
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

    private static object? Scalar(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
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
}

/// <summary>数据集规模常量（与 BLL 的归一化规则保持一致，避免 DAL 依赖 BLL）。</summary>
internal static class YardSerSizes
{
    public const int Small = 2000;
}
