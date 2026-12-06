using Microsoft.Data.Sqlite;
using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// SQLite + 内存缓存仓储实现。
/// 构造时保证数据库已初始化，并把 192 个垛位与 10000 张钢板一次性加载进内存，
/// 后续查询全部走内存（10⁴ 量级响应远低于 100ms）。
/// </summary>
public sealed class SqliteYardRepository : IYardRepository
{
    private readonly List<Pile> _piles;
    private readonly List<Plate> _plates;
    private readonly Dictionary<string, Plate> _platesById;

    public SqliteYardRepository(string dbFilePath)
    {
        DatabaseFilePath = Path.GetFullPath(dbFilePath);
        YardDbInitializer.EnsureInitialized(DatabaseFilePath);

        using var connection = new SqliteConnection(YardDbInitializer.BuildConnectionString(DatabaseFilePath));
        connection.Open();
        _piles = LoadPiles(connection);
        _plates = LoadPlates(connection);
        _platesById = _plates.ToDictionary(plate => plate.PlateId, StringComparer.Ordinal);
    }

    public string DatabaseFilePath { get; }

    public int TotalPlateCount => _plates.Count;

    public IReadOnlyList<Pile> GetPiles() => _piles;

    public IReadOnlyList<Plate> GetPlates(int take)
    {
        if (take <= 0)
        {
            return Array.Empty<Plate>();
        }

        return take >= _plates.Count ? _plates : _plates.GetRange(0, take);
    }

    public Plate? GetPlateById(string plateId) =>
        !string.IsNullOrEmpty(plateId) && _platesById.TryGetValue(plateId, out var plate) ? plate : null;

    private static List<Pile> LoadPiles(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT pile_id, bay_id, row_no, col_no, center_x, center_z, max_layers " +
            "FROM piles ORDER BY bay_id, col_no, row_no";

        var piles = new List<Pile>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            piles.Add(new Pile
            {
                PileId = reader.GetString(0),
                BayId = reader.GetString(1),
                Row = reader.GetInt32(2),
                Col = reader.GetInt32(3),
                CenterX = reader.GetDouble(4),
                CenterZ = reader.GetDouble(5),
                MaxLayers = reader.GetInt32(6),
            });
        }

        return piles;
    }

    private static List<Plate> LoadPlates(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT seq, plate_id, plate_no, ship_no, block_no, grade, status, pile_id, layer_index, " +
            "length_mm, width_mm, thickness_mm, weight_tons, pos_x, pos_y, pos_z, heat_no, mill_name, " +
            "stock_in_time, pretreat_time, work_order_no, next_process, inspection_cert_no, surface_grade " +
            "FROM plates ORDER BY seq";

        var plates = new List<Plate>(PlateSeedGenerator.TotalPlates);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            plates.Add(new Plate
            {
                Seq = reader.GetInt32(0),
                PlateId = reader.GetString(1),
                PlateNo = reader.GetString(2),
                ShipNo = reader.GetString(3),
                BlockNo = reader.GetString(4),
                Grade = reader.GetString(5),
                Status = reader.GetString(6),
                PileId = reader.GetString(7),
                LayerIndex = reader.GetInt32(8),
                LengthMm = reader.GetInt32(9),
                WidthMm = reader.GetInt32(10),
                ThicknessMm = reader.GetInt32(11),
                WeightTons = reader.GetDouble(12),
                PosX = reader.GetDouble(13),
                PosY = reader.GetDouble(14),
                PosZ = reader.GetDouble(15),
                HeatNo = reader.GetString(16),
                MillName = reader.GetString(17),
                StockInTime = reader.GetString(18),
                PretreatTime = reader.IsDBNull(19) ? null : reader.GetString(19),
                WorkOrderNo = reader.IsDBNull(20) ? null : reader.GetString(20),
                NextProcess = reader.GetString(21),
                InspectionCertNo = reader.GetString(22),
                SurfaceGrade = reader.GetString(23),
            });
        }

        return plates;
    }
}