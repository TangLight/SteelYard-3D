using Microsoft.Data.Sqlite;
using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 零配置 SQLite 初始化：在应用目录自动创建单文件库、建表，
/// 并在表为空时按确定性种子批量事务写入 192 个垛位与 10000 张钢板。
/// </summary>
public static class YardDbInitializer
{
    private const string PileInsertSql =
        "INSERT INTO piles (pile_id, bay_id, row_no, col_no, center_x, center_z, max_layers) " +
        "VALUES ($pileId, $bayId, $row, $col, $centerX, $centerZ, $maxLayers)";

    private const string PlateInsertSql =
        "INSERT INTO plates (seq, plate_id, plate_no, ship_no, block_no, grade, status, pile_id, layer_index, " +
        "length_mm, width_mm, thickness_mm, weight_tons, pos_x, pos_y, pos_z, heat_no, mill_name, stock_in_time, " +
        "pretreat_time, work_order_no, next_process, inspection_cert_no, surface_grade) " +
        "VALUES ($seq, $plateId, $plateNo, $shipNo, $blockNo, $grade, $status, $pileId, $layerIndex, " +
        "$lengthMm, $widthMm, $thicknessMm, $weightTons, $posX, $posY, $posZ, $heatNo, $millName, $stockInTime, " +
        "$pretreatTime, $workOrderNo, $nextProcess, $inspectionCertNo, $surfaceGrade)";

    /// <summary>构建连接字符串（单文件数据源）。</summary>
    public static string BuildConnectionString(string dbFilePath) => $"Data Source={Path.GetFullPath(dbFilePath)}";

    /// <summary>
    /// 确保数据库已初始化（幂等：仅当 plates 表为空时才播种，重复调用不会重复写入）。
    /// </summary>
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
        CreateSchema(connection);

        if (ReadCount(connection, "plates") == 0)
        {
            Seed(connection);
        }
    }

    private static void CreateSchema(SqliteConnection connection)
    {
        Execute(connection,
            "CREATE TABLE IF NOT EXISTS piles (" +
            "pile_id TEXT PRIMARY KEY, bay_id TEXT NOT NULL, row_no INTEGER NOT NULL, col_no INTEGER NOT NULL, " +
            "center_x REAL NOT NULL, center_z REAL NOT NULL, max_layers INTEGER NOT NULL)");

        Execute(connection,
            "CREATE TABLE IF NOT EXISTS plates (" +
            "seq INTEGER PRIMARY KEY, plate_id TEXT NOT NULL UNIQUE, plate_no TEXT NOT NULL, ship_no TEXT NOT NULL, " +
            "block_no TEXT NOT NULL, grade TEXT NOT NULL, status TEXT NOT NULL, pile_id TEXT NOT NULL, " +
            "layer_index INTEGER NOT NULL, length_mm INTEGER NOT NULL, width_mm INTEGER NOT NULL, " +
            "thickness_mm INTEGER NOT NULL, weight_tons REAL NOT NULL, pos_x REAL NOT NULL, pos_y REAL NOT NULL, " +
            "pos_z REAL NOT NULL, heat_no TEXT NOT NULL, mill_name TEXT NOT NULL, stock_in_time TEXT NOT NULL, " +
            "pretreat_time TEXT NULL, work_order_no TEXT NULL, next_process TEXT NOT NULL, " +
            "inspection_cert_no TEXT NOT NULL, surface_grade TEXT NOT NULL)");

        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_plates_pile ON plates (pile_id)");
        Execute(connection, "CREATE INDEX IF NOT EXISTS idx_plates_ship ON plates (ship_no)");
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
        var row = command.Parameters.Add("$row", SqliteType.Integer);
        var col = command.Parameters.Add("$col", SqliteType.Integer);
        var centerX = command.Parameters.Add("$centerX", SqliteType.Real);
        var centerZ = command.Parameters.Add("$centerZ", SqliteType.Real);
        var maxLayers = command.Parameters.Add("$maxLayers", SqliteType.Integer);

        foreach (var pile in piles)
        {
            pileId.Value = pile.PileId;
            bayId.Value = pile.BayId;
            row.Value = pile.Row;
            col.Value = pile.Col;
            centerX.Value = pile.CenterX;
            centerZ.Value = pile.CenterZ;
            maxLayers.Value = pile.MaxLayers;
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
        var shipNo = command.Parameters.Add("$shipNo", SqliteType.Text);
        var blockNo = command.Parameters.Add("$blockNo", SqliteType.Text);
        var grade = command.Parameters.Add("$grade", SqliteType.Text);
        var status = command.Parameters.Add("$status", SqliteType.Text);
        var pileId = command.Parameters.Add("$pileId", SqliteType.Text);
        var layerIndex = command.Parameters.Add("$layerIndex", SqliteType.Integer);
        var lengthMm = command.Parameters.Add("$lengthMm", SqliteType.Integer);
        var widthMm = command.Parameters.Add("$widthMm", SqliteType.Integer);
        var thicknessMm = command.Parameters.Add("$thicknessMm", SqliteType.Integer);
        var weightTons = command.Parameters.Add("$weightTons", SqliteType.Real);
        var posX = command.Parameters.Add("$posX", SqliteType.Real);
        var posY = command.Parameters.Add("$posY", SqliteType.Real);
        var posZ = command.Parameters.Add("$posZ", SqliteType.Real);
        var heatNo = command.Parameters.Add("$heatNo", SqliteType.Text);
        var millName = command.Parameters.Add("$millName", SqliteType.Text);
        var stockInTime = command.Parameters.Add("$stockInTime", SqliteType.Text);
        var pretreatTime = command.Parameters.Add("$pretreatTime", SqliteType.Text);
        var workOrderNo = command.Parameters.Add("$workOrderNo", SqliteType.Text);
        var nextProcess = command.Parameters.Add("$nextProcess", SqliteType.Text);
        var inspectionCertNo = command.Parameters.Add("$inspectionCertNo", SqliteType.Text);
        var surfaceGrade = command.Parameters.Add("$surfaceGrade", SqliteType.Text);

        foreach (var plate in plates)
        {
            seq.Value = plate.Seq;
            plateId.Value = plate.PlateId;
            plateNo.Value = plate.PlateNo;
            shipNo.Value = plate.ShipNo;
            blockNo.Value = plate.BlockNo;
            grade.Value = plate.Grade;
            status.Value = plate.Status;
            pileId.Value = plate.PileId;
            layerIndex.Value = plate.LayerIndex;
            lengthMm.Value = plate.LengthMm;
            widthMm.Value = plate.WidthMm;
            thicknessMm.Value = plate.ThicknessMm;
            weightTons.Value = plate.WeightTons;
            posX.Value = plate.PosX;
            posY.Value = plate.PosY;
            posZ.Value = plate.PosZ;
            heatNo.Value = plate.HeatNo;
            millName.Value = plate.MillName;
            stockInTime.Value = plate.StockInTime;
            pretreatTime.Value = (object?)plate.PretreatTime ?? DBNull.Value;
            workOrderNo.Value = (object?)plate.WorkOrderNo ?? DBNull.Value;
            nextProcess.Value = plate.NextProcess;
            inspectionCertNo.Value = plate.InspectionCertNo;
            surfaceGrade.Value = plate.SurfaceGrade;
            command.ExecuteNonQuery();
        }
    }

    private static long ReadCount(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)(command.ExecuteScalar() ?? 0L);
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}