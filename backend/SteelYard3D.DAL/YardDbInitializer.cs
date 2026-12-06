using Microsoft.Data.Sqlite;
using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 零配置 SQLite 初始化：在应用目录自动创建单文件库、建表（含 HistoryMove 移库履历），
/// 并在表为空时按确定性种子批量事务写入 192 个垛位与 10000 张钢板。
/// 含 schema_version 版本守卫：结构升级时自动重建，保证演示库与新字段契约一致。
/// </summary>
public static class YardDbInitializer
{
    private const int SchemaVersion = 2;

    private const string PileInsertSql =
        "INSERT INTO piles (pile_id, bay_id, bay, area, location, row_no, col_no, center_x, center_z, max_layers, layout_type, yard_name) " +
        "VALUES ($pileId, $bayId, $bay, $area, $location, $row, $col, $centerX, $centerZ, $maxLayers, $layoutType, $yardName)";

    private const string PlateInsertSql =
        "INSERT INTO plates (seq, plate_id, plate_no, uniq_no, pat_no, batch_no, ship_no, source_ship, block_no, clscd, itqlt, grade, " +
        "status, raw_status, plate_type, is_urgent, is_qualified, is_abnormal, pile_id, bay, area, location, layer_index, " +
        "length_mm, width_mm, thickness_mm, weight_kg, weight_tons, pos_x, pos_y, pos_z, heat_no, mill_name, stock_in_time, " +
        "pretreat_time, work_order_no, nest_id, cutting_type, cutting_station, flow, next_process, inspection_cert_no, surface_grade, " +
        "car_no, project_no, ass_dsc, yard_name, layout_type, is_stp, move_date, move_date_plan_time, move_date_planner, inv_remark, bom_remark) " +
        "VALUES ($seq, $plateId, $plateNo, $uniqNo, $patNo, $batchNo, $shipNo, $sourceShip, $blockNo, $clscd, $itqlt, $grade, " +
        "$status, $rawStatus, $plateType, $isUrgent, $isQualified, $isAbnormal, $pileId, $bay, $area, $location, $layerIndex, " +
        "$lengthMm, $widthMm, $thicknessMm, $weightKg, $weightTons, $posX, $posY, $posZ, $heatNo, $millName, $stockInTime, " +
        "$pretreatTime, $workOrderNo, $nestId, $cuttingType, $cuttingStation, $flow, $nextProcess, $inspectionCertNo, $surfaceGrade, " +
        "$carNo, $projectNo, $assDsc, $yardName, $layoutType, $isStp, $moveDate, $moveDatePlanTime, $moveDatePlanner, $invRemark, $bomRemark)";

    /// <summary>构建连接字符串（单文件数据源）。</summary>
    public static string BuildConnectionString(string dbFilePath) => $"Data Source={Path.GetFullPath(dbFilePath)}";

    /// <summary>确保数据库已初始化（幂等：仅当 plates 表为空时才播种，重复调用不会重复写入）。</summary>
    public static void EnsureInitialized(string dbFilePath)
    {
        var fullPath = Path.GetFullPath(dbFilePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var connection = new SqliteConnection(BuildConnectionString(fullPath));
        connection.Open();
        EnsureSchema(connection);

        if (ReadCount(connection, "plates") == 0)
        {
            Seed(connection);
        }
    }

    private static void EnsureSchema(SqliteConnection connection)
    {
        Execute(connection, "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)");

        var current = ReadMeta(connection, "schema_version");
        if (!string.Equals(current, SchemaVersion.ToString(), StringComparison.Ordinal))
        {
            Execute(connection, "DROP TABLE IF EXISTS history_move");
            Execute(connection, "DROP TABLE IF EXISTS plates");
            Execute(connection, "DROP TABLE IF EXISTS piles");
            Execute(connection, "DELETE FROM meta");
            WriteMeta(connection, "schema_version", SchemaVersion.ToString());
        }

        Execute(connection,
            "CREATE TABLE IF NOT EXISTS piles (" +
            "pile_id TEXT PRIMARY KEY, bay_id TEXT NOT NULL, bay TEXT NOT NULL, area TEXT NOT NULL, location TEXT NOT NULL, " +
            "row_no INTEGER NOT NULL, col_no INTEGER NOT NULL, center_x REAL NOT NULL, center_z REAL NOT NULL, " +
            "max_layers INTEGER NOT NULL, layout_type TEXT NULL, yard_name TEXT NULL)");

        Execute(connection,
            "CREATE TABLE IF NOT EXISTS plates (" +
            "seq INTEGER PRIMARY KEY, plate_id TEXT NOT NULL UNIQUE, plate_no TEXT NOT NULL, uniq_no TEXT NOT NULL, " +
            "pat_no TEXT NOT NULL, batch_no TEXT NOT NULL, ship_no TEXT NOT NULL, source_ship TEXT NOT NULL, block_no TEXT NOT NULL, " +
            "clscd TEXT NOT NULL, itqlt TEXT NOT NULL, grade TEXT NOT NULL, status TEXT NOT NULL, raw_status TEXT NOT NULL, " +
            "plate_type TEXT NULL, is_urgent INTEGER NOT NULL, is_qualified INTEGER NULL, is_abnormal INTEGER NOT NULL, " +
            "pile_id TEXT NOT NULL, bay TEXT NOT NULL, area TEXT NOT NULL, location TEXT NOT NULL, layer_index INTEGER NOT NULL, " +
            "length_mm INTEGER NOT NULL, width_mm INTEGER NOT NULL, thickness_mm INTEGER NOT NULL, weight_kg REAL NOT NULL, " +
            "weight_tons REAL NOT NULL, pos_x REAL NOT NULL, pos_y REAL NOT NULL, pos_z REAL NOT NULL, heat_no TEXT NOT NULL, " +
            "mill_name TEXT NOT NULL, stock_in_time TEXT NOT NULL, pretreat_time TEXT NULL, work_order_no TEXT NULL, nest_id TEXT NULL, " +
            "cutting_type TEXT NULL, cutting_station TEXT NULL, flow TEXT NULL, next_process TEXT NOT NULL, inspection_cert_no TEXT NOT NULL, " +
            "surface_grade TEXT NOT NULL, car_no TEXT NULL, project_no TEXT NULL, ass_dsc TEXT NULL, yard_name TEXT NULL, " +
            "layout_type TEXT NULL, is_stp TEXT NULL, move_date TEXT NULL, move_date_plan_time TEXT NULL, move_date_planner TEXT NULL, " +
            "inv_remark TEXT NULL, bom_remark TEXT NULL)");

        Execute(connection,
            "CREATE TABLE IF NOT EXISTS history_move (" +
            "id INTEGER PRIMARY KEY AUTOINCREMENT, uniq_no TEXT NOT NULL, operate_time TEXT NOT NULL, move_user TEXT NOT NULL, " +
            "program_type TEXT NOT NULL, from_bay TEXT NOT NULL, from_area TEXT NOT NULL, from_location TEXT NOT NULL, " +
            "from_layer INTEGER NOT NULL, to_bay TEXT NOT NULL, to_area TEXT NOT NULL, to_location TEXT NOT NULL, " +
            "to_layer INTEGER NOT NULL, remark TEXT NOT NULL)");

        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_plates_pile ON plates (bay, area, location)");
        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_plates_ship ON plates (ship_no)");
        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_plates_uniq ON plates (uniq_no)");
        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_history_uniq ON history_move (uniq_no)");
    }

    private static void Seed(SqliteConnection connection)
    {
        var piles = YardCatalog.BuildPiles();
        var plates = PlateSeedGenerator.Generate(piles);

        using var transaction = connection.BeginTransaction();
        InsertPiles(connection, transaction, piles);
        InsertPlates(connection, transaction, plates);
        transaction.Commit();
    }

    private static void InsertPiles(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<Pile> piles)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = PileInsertSql;

        var pileId = command.Parameters.Add("$pileId", SqliteType.Text);
        var bayId = command.Parameters.Add("$bayId", SqliteType.Text);
        var bay = command.Parameters.Add("$bay", SqliteType.Text);
        var area = command.Parameters.Add("$area", SqliteType.Text);
        var location = command.Parameters.Add("$location", SqliteType.Text);
        var row = command.Parameters.Add("$row", SqliteType.Integer);
        var col = command.Parameters.Add("$col", SqliteType.Integer);
        var centerX = command.Parameters.Add("$centerX", SqliteType.Real);
        var centerZ = command.Parameters.Add("$centerZ", SqliteType.Real);
        var maxLayers = command.Parameters.Add("$maxLayers", SqliteType.Integer);
        var layoutType = command.Parameters.Add("$layoutType", SqliteType.Text);
        var yardName = command.Parameters.Add("$yardName", SqliteType.Text);

        foreach (var pile in piles)
        {
            pileId.Value = pile.PileId;
            bayId.Value = pile.BayId;
            bay.Value = pile.Bay;
            area.Value = pile.Area;
            location.Value = pile.Location;
            row.Value = pile.Row;
            col.Value = pile.Col;
            centerX.Value = pile.CenterX;
            centerZ.Value = pile.CenterZ;
            maxLayers.Value = pile.MaxLayers;
            layoutType.Value = Value(pile.LayoutType);
            yardName.Value = Value(pile.YardName);
            command.ExecuteNonQuery();
        }
    }

    private static void InsertPlates(SqliteConnection connection, SqliteTransaction transaction, IReadOnlyList<Plate> plates)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = PlateInsertSql;

        var seq = command.Parameters.Add("$seq", SqliteType.Integer);
        var plateId = command.Parameters.Add("$plateId", SqliteType.Text);
        var plateNo = command.Parameters.Add("$plateNo", SqliteType.Text);
        var uniqNo = command.Parameters.Add("$uniqNo", SqliteType.Text);
        var patNo = command.Parameters.Add("$patNo", SqliteType.Text);
        var batchNo = command.Parameters.Add("$batchNo", SqliteType.Text);
        var shipNo = command.Parameters.Add("$shipNo", SqliteType.Text);
        var sourceShip = command.Parameters.Add("$sourceShip", SqliteType.Text);
        var blockNo = command.Parameters.Add("$blockNo", SqliteType.Text);
        var clscd = command.Parameters.Add("$clscd", SqliteType.Text);
        var itqlt = command.Parameters.Add("$itqlt", SqliteType.Text);
        var grade = command.Parameters.Add("$grade", SqliteType.Text);
        var status = command.Parameters.Add("$status", SqliteType.Text);
        var rawStatus = command.Parameters.Add("$rawStatus", SqliteType.Text);
        var plateType = command.Parameters.Add("$plateType", SqliteType.Text);
        var isUrgent = command.Parameters.Add("$isUrgent", SqliteType.Integer);
        var isQualified = command.Parameters.Add("$isQualified", SqliteType.Integer);
        var isAbnormal = command.Parameters.Add("$isAbnormal", SqliteType.Integer);
        var pileId = command.Parameters.Add("$pileId", SqliteType.Text);
        var bay = command.Parameters.Add("$bay", SqliteType.Text);
        var area = command.Parameters.Add("$area", SqliteType.Text);
        var location = command.Parameters.Add("$location", SqliteType.Text);
        var layerIndex = command.Parameters.Add("$layerIndex", SqliteType.Integer);
        var lengthMm = command.Parameters.Add("$lengthMm", SqliteType.Integer);
        var widthMm = command.Parameters.Add("$widthMm", SqliteType.Integer);
        var thicknessMm = command.Parameters.Add("$thicknessMm", SqliteType.Integer);
        var weightKg = command.Parameters.Add("$weightKg", SqliteType.Real);
        var weightTons = command.Parameters.Add("$weightTons", SqliteType.Real);
        var posX = command.Parameters.Add("$posX", SqliteType.Real);
        var posY = command.Parameters.Add("$posY", SqliteType.Real);
        var posZ = command.Parameters.Add("$posZ", SqliteType.Real);
        var heatNo = command.Parameters.Add("$heatNo", SqliteType.Text);
        var millName = command.Parameters.Add("$millName", SqliteType.Text);
        var stockInTime = command.Parameters.Add("$stockInTime", SqliteType.Text);
        var pretreatTime = command.Parameters.Add("$pretreatTime", SqliteType.Text);
        var workOrderNo = command.Parameters.Add("$workOrderNo", SqliteType.Text);
        var nestId = command.Parameters.Add("$nestId", SqliteType.Text);
        var cuttingType = command.Parameters.Add("$cuttingType", SqliteType.Text);
        var cuttingStation = command.Parameters.Add("$cuttingStation", SqliteType.Text);
        var flow = command.Parameters.Add("$flow", SqliteType.Text);
        var nextProcess = command.Parameters.Add("$nextProcess", SqliteType.Text);
        var inspectionCertNo = command.Parameters.Add("$inspectionCertNo", SqliteType.Text);
        var surfaceGrade = command.Parameters.Add("$surfaceGrade", SqliteType.Text);
        var carNo = command.Parameters.Add("$carNo", SqliteType.Text);
        var projectNo = command.Parameters.Add("$projectNo", SqliteType.Text);
        var assDsc = command.Parameters.Add("$assDsc", SqliteType.Text);
        var yardName = command.Parameters.Add("$yardName", SqliteType.Text);
        var layoutType = command.Parameters.Add("$layoutType", SqliteType.Text);
        var isStp = command.Parameters.Add("$isStp", SqliteType.Text);
        var moveDate = command.Parameters.Add("$moveDate", SqliteType.Text);
        var moveDatePlanTime = command.Parameters.Add("$moveDatePlanTime", SqliteType.Text);
        var moveDatePlanner = command.Parameters.Add("$moveDatePlanner", SqliteType.Text);
        var invRemark = command.Parameters.Add("$invRemark", SqliteType.Text);
        var bomRemark = command.Parameters.Add("$bomRemark", SqliteType.Text);

        foreach (var plate in plates)
        {
            seq.Value = plate.Seq;
            plateId.Value = plate.PlateId;
            plateNo.Value = plate.PlateNo;
            uniqNo.Value = plate.UniqNo;
            patNo.Value = plate.PatNo;
            batchNo.Value = plate.BatchNo;
            shipNo.Value = plate.ShipNo;
            sourceShip.Value = plate.SourceShip;
            blockNo.Value = plate.BlockNo;
            clscd.Value = plate.Clscd;
            itqlt.Value = plate.Itqlt;
            grade.Value = plate.Grade;
            status.Value = plate.Status;
            rawStatus.Value = plate.RawStatus;
            plateType.Value = Value(plate.PlateType);
            isUrgent.Value = plate.IsUrgent ? 1 : 0;
            isQualified.Value = plate.IsQualified is null ? DBNull.Value : plate.IsQualified.Value ? 1 : 0;
            isAbnormal.Value = plate.IsAbnormal ? 1 : 0;
            pileId.Value = plate.PileId;
            bay.Value = plate.Bay;
            area.Value = plate.Area;
            location.Value = plate.Location;
            layerIndex.Value = plate.LayerIndex;
            lengthMm.Value = plate.LengthMm;
            widthMm.Value = plate.WidthMm;
            thicknessMm.Value = plate.ThicknessMm;
            weightKg.Value = plate.WeightKg;
            weightTons.Value = plate.WeightTons;
            posX.Value = plate.PosX;
            posY.Value = plate.PosY;
            posZ.Value = plate.PosZ;
            heatNo.Value = plate.HeatNo;
            millName.Value = plate.MillName;
            stockInTime.Value = plate.StockInTime;
            pretreatTime.Value = Value(plate.PretreatTime);
            workOrderNo.Value = Value(plate.WorkOrderNo);
            nestId.Value = Value(plate.NestId);
            cuttingType.Value = Value(plate.CuttingType);
            cuttingStation.Value = Value(plate.CuttingStation);
            flow.Value = Value(plate.Flow);
            nextProcess.Value = plate.NextProcess;
            inspectionCertNo.Value = plate.InspectionCertNo;
            surfaceGrade.Value = plate.SurfaceGrade;
            carNo.Value = Value(plate.CarNo);
            projectNo.Value = Value(plate.ProjectNo);
            assDsc.Value = Value(plate.AssDsc);
            yardName.Value = Value(plate.YardName);
            layoutType.Value = Value(plate.LayoutType);
            isStp.Value = Value(plate.IsStp);
            moveDate.Value = Value(plate.MoveDate);
            moveDatePlanTime.Value = Value(plate.MoveDatePlanTime);
            moveDatePlanner.Value = Value(plate.MoveDatePlanner);
            invRemark.Value = Value(plate.InvRemark);
            bomRemark.Value = Value(plate.BomRemark);
            command.ExecuteNonQuery();
        }
    }

    private static object Value(string? value) => string.IsNullOrEmpty(value) ? DBNull.Value : value;

    private static long ReadCount(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)(command.ExecuteScalar() ?? 0L);
    }

    private static string? ReadMeta(SqliteConnection connection, string key)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM meta WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        var result = command.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    private static void WriteMeta(SqliteConnection connection, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO meta (key, value) VALUES ($key, $value)";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
