using SteelYard3D.Entity;

namespace SteelYard3D.DAL;

/// <summary>
/// 确定性演示数据生成器。
/// 固定随机种子 Random(20260601)，采用"轮询垛位逐层铺放"算法一次性生成 10000 张钢板：
///   第 i 张（i 从 0 计）落在第 (i % 192) 个垛位、层号 = i / 192 + 1，
/// 因此取前 2000 张时每个垛位内 layerIndex 天然从 1 连续递增，
/// 且同一垛位同一层的 posY 与全量 10000 张完全一致（前 2000 张是 10000 张的严格前缀子集）。
/// 同时补齐原钢材系统 SteelINV 的真实字段（UniqNo / PatNo / BatchNo / CLSCD / ITQLT / BAY / AREA / LOCATION / Weight / Status 等）。
/// </summary>
public static class PlateSeedGenerator
{
    /// <summary>固定随机种子。</summary>
    public const int Seed = 20260601;

    /// <summary>确定性生成的总钢板数。</summary>
    public const int TotalPlates = 10000;

    /// <summary>枕木垫高（米）。</summary>
    public const double BaseY = StackMath.BaseY;

    /// <summary>层间垫木/空气微缝（米）。</summary>
    public const double GapY = StackMath.GapY;

    /// <summary>钢材密度（吨/立方米）。</summary>
    public const double DensitySteel = StackMath.DensitySteel;

    private const int NormalLengthMinMm = 6000;
    private const int NormalLengthMaxMm = 12000;
    private const int RemnantLengthMinMm = 2200;
    private const int RemnantLengthMaxMm = 5500;
    private const int WidthMinMm = 1800;
    private const int WidthMaxMm = 3200;
    private const int ThicknessMinMm = 10;
    private const int ThicknessMaxMm = 36;

    private const string DefaultClscd = "CCS";

    private static readonly string[] MillNames =
    {
        "演示钢厂一号（虚拟）", "演示钢厂二号（虚拟）", "演示钢厂三号（虚拟）",
    };

    private static readonly string[] NextProcesses =
    {
        "抛丸预处理", "数控切割下料", "平面分段装焊", "入库堆存",
    };

    /// <summary>生成 10000 张钢板。厚度、重量、空间堆叠坐标全部由固定种子确定性推导。</summary>
    /// <param name="piles">垛位列表（顺序即铺放轮询顺序，必须全局一致）。</param>
    public static List<Plate> Generate(IReadOnlyList<Pile> piles)
    {
        if (piles.Count == 0)
        {
            throw new InvalidOperationException("垛位列表不能为空");
        }

        var rng = new Random(Seed);
        var pileCount = piles.Count;

        // 每个垛位当前顶面高度（含 0.12m 枕木垫高与已放置钢板的真实厚度及层间微缝）
        var topY = new double[pileCount];
        for (var i = 0; i < pileCount; i++)
        {
            topY[i] = BaseY;
        }

        var plates = new List<Plate>(TotalPlates);
        for (var i = 0; i < TotalPlates; i++)
        {
            var pileIdx = i % pileCount;
            var layerIndex = i / pileCount + 1; // 自下而上，从 1 开始
            var pile = piles[pileIdx];

            // 每张钢板固定抽取 6 个随机数（顺序固定），保证前缀子集性质不被分支破坏。
            var shipNo = ShipCatalog.ShipNos[rng.Next(ShipCatalog.ShipNos.Count)];
            var grade = SteelGrades.All[rng.Next(SteelGrades.All.Count)];
            var targetStatus = PlateStatuses.All[rng.Next(PlateStatuses.All.Count)];
            var lengthMm = targetStatus == PlateStatuses.Remnant
                ? rng.Next(RemnantLengthMinMm, RemnantLengthMaxMm + 1)
                : rng.Next(NormalLengthMinMm, NormalLengthMaxMm + 1);
            var widthMm = rng.Next(WidthMinMm, WidthMaxMm + 1);
            var thicknessMm = rng.Next(ThicknessMinMm, ThicknessMaxMm + 1);

            var lengthM = lengthMm / 1000.0;
            var widthM = widthMm / 1000.0;
            var thicknessM = thicknessMm / 1000.0;
            var weightTons = Math.Round(lengthM * widthM * thicknessM * DensitySteel, 3);
            var weightKg = Math.Round(weightTons * 1000.0, 3);

            // 第 k 层钢板中心 Y = 下方所有钢板顶面高度之和 + 本层半厚。
            // 严禁固定层高，否则会出现穿模或悬空；每层叠放后顶面再抬升"本层厚度 + 微缝"。
            var centerY = topY[pileIdx] + thicknessM / 2.0;
            topY[pileIdx] = centerY + thicknessM / 2.0 + GapY;

            var seq = i + 1;
            var stockInTime = new DateTime(2026, 3, 2, 7, 30, 0).AddMinutes(seq * 13.0);
            var stockInText = stockInTime.ToString("yyyy-MM-ddTHH:mm:ss");

            // 由目标三维状态反推原系统真实字段，再经统一的归并器回算，确保演示与真实库映射逻辑一致。
            var rawStatus = targetStatus == PlateStatuses.Pretreated
                ? PlateStatusMapper.PretreatedText
                : "在库";
            var plateType = targetStatus == PlateStatuses.Remnant ? PlateStatusMapper.RemnantText : "整板";
            var isQualified = targetStatus != PlateStatuses.PendingInspect;
            var isUrgent = targetStatus == PlateStatuses.ReservedWO;
            var workOrderNo = targetStatus == PlateStatuses.ReservedWO ? $"WO-2026-{seq:D5}" : null;
            var isAbnormal = seq % 41 == 0;

            var itqlt = grade.StartsWith(DefaultClscd + "-", StringComparison.Ordinal)
                ? grade.Substring(DefaultClscd.Length + 1)
                : grade;
            var combinedGrade = PlateStatusMapper.CombineGrade(DefaultClscd, itqlt);
            var status = PlateStatusMapper.Map(plateType, rawStatus, workOrderNo, isUrgent, isQualified, false);

            var surfaceGrade = status == PlateStatuses.PendingInspect ? "未质检" : isAbnormal ? "不合格" : "合格";

            plates.Add(new Plate
            {
                Seq = seq,
                PlateId = $"PL-{seq:D5}",
                PlateNo = $"{shipNo}-P{seq:D5}",
                UniqNo = $"PL-{seq:D5}",
                PatNo = $"PAT-{seq:D5}",
                BatchNo = $"BN{100000 + (seq * 3571) % 900000}",
                ShipNo = shipNo,
                SourceShip = shipNo,
                BlockNo = $"BLK-{(seq % 60) + 1:D2}",
                Clscd = DefaultClscd,
                Itqlt = itqlt,
                Grade = combinedGrade,
                Status = status,
                RawStatus = rawStatus,
                PlateType = plateType,
                IsUrgent = isUrgent,
                IsQualified = isQualified,
                IsAbnormal = isAbnormal,
                PileId = pile.PileId,
                Bay = pile.Bay,
                Area = pile.Area,
                Location = pile.Location,
                LayerIndex = layerIndex,
                LengthMm = lengthMm,
                WidthMm = widthMm,
                ThicknessMm = thicknessMm,
                WeightKg = weightKg,
                WeightTons = weightTons,
                PosX = pile.CenterX,
                PosY = Math.Round(centerY, 4),
                PosZ = pile.CenterZ,
                HeatNo = $"HT{100000 + (seq * 7919) % 800000}",
                MillName = MillNames[seq % MillNames.Length],
                StockInTime = stockInText,
                PretreatTime = targetStatus is PlateStatuses.Pretreated or PlateStatuses.ReservedWO
                    ? stockInTime.AddHours(6).ToString("yyyy-MM-ddTHH:mm:ss")
                    : null,
                WorkOrderNo = workOrderNo,
                NestId = targetStatus is PlateStatuses.ReservedWO or PlateStatuses.Remnant ? $"NEST-{seq:D5}" : null,
                CuttingType = targetStatus == PlateStatuses.ReservedWO ? "等离子切割" : null,
                CuttingStation = targetStatus == PlateStatuses.ReservedWO ? $"CS-{(seq % 8) + 1:D2}" : null,
                Flow = targetStatus == PlateStatuses.ReservedWO ? "切割下料" : targetStatus == PlateStatuses.Remnant ? "余料回库" : "待排产",
                NextProcess = NextProcesses[seq % NextProcesses.Length],
                InspectionCertNo = $"IC-{seq:D5}-{(seq % 9) + 1}",
                SurfaceGrade = surfaceGrade,
                CarNo = null,
                ProjectNo = $"PRJ-{shipNo}",
                AssDsc = $"分段 BLK-{(seq % 60) + 1:D2}",
                YardName = pile.YardName ?? YardCatalog.DemoYardName,
                LayoutType = pile.LayoutType ?? YardCatalog.DemoShelfType,
                IsStp = "钢材",
                MoveDate = stockInText,
                MoveDatePlanTime = null,
                MoveDatePlanner = null,
                InvRemark = null,
                BomRemark = null,
            });
        }

        return plates;
    }
}
