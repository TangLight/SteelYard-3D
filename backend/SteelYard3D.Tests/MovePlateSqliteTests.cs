using SteelYard3D.DAL;
using SteelYard3D.Entity;

namespace SteelYard3D.Tests;

/// <summary>
/// SQLite 演示库的移垛写回事务：
/// 源垛上层下沉、目标垛置顶、HistoryMove 落库、sync-version 令牌变化，以及 AllowWriteBack=false 只读拦截。
/// </summary>
public class MovePlateSqliteTests
{
    private const string SourcePile = "A-01-01";
    private const string TargetPile = "B-06-16";

    [Fact]
    public void MovePlate_RecomputesStacks_WritesHistory_AndChangesVersionToken()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steelyard3d_move_{Guid.NewGuid():N}.db");
        try
        {
            var repository = new SqliteYardRepository(path);

            var source = repository.GetPlates(20000)
                .Where(plate => plate.PileId == SourcePile)
                .OrderBy(plate => plate.LayerIndex)
                .ToList();
            Assert.True(source.Count >= 3, "源垛至少应有 3 张钢板以校验上层下沉");

            var moved = source[1];   // 第 2 层
            var upper = source[2];   // 第 3 层，移垛后应下沉至第 2 层
            var upperPosYBefore = upper.PosY;
            var movedUniq = moved.UniqNo;

            var targetTopBefore = repository.GetPlates(20000)
                .Where(plate => plate.PileId == TargetPile)
                .Select(plate => plate.LayerIndex)
                .DefaultIfEmpty(0)
                .Max();

            var tokenBefore = repository.GetSyncVersion().VersionToken;

            var outcome = repository.MovePlate(new MovePlateCommand
            {
                UniqNo = movedUniq,
                ToBay = "B",
                ToArea = "06",
                ToLocation = "16",
                OperatorName = "单元测试",
                Remark = "MovePlateSqliteTests",
            });

            Assert.True(outcome.Success, outcome.Message);
            Assert.Equal(200, outcome.Code);
            Assert.Equal(SourcePile, outcome.FromPosition);
            Assert.Equal(TargetPile, outcome.ToPosition);
            Assert.Equal(targetTopBefore + 1, outcome.ToLayer);

            // 源垛：上层钢板层号减 1 且 posY 下沉，层号仍连续
            var reloadedSource = repository.GetPlates(20000)
                .Where(plate => plate.PileId == SourcePile)
                .OrderBy(plate => plate.LayerIndex)
                .ToList();
            var upperAfter = reloadedSource.Single(plate => plate.UniqNo == upper.UniqNo);
            Assert.Equal(2, upperAfter.LayerIndex);
            Assert.True(upperAfter.PosY < upperPosYBefore, "移走第 2 层后，第 3 层应下沉");
            Assert.DoesNotContain(reloadedSource, plate => plate.UniqNo == movedUniq);
            Assert.Equal(Enumerable.Range(1, reloadedSource.Count), reloadedSource.Select(plate => plate.LayerIndex));

            // 目标垛：被移动钢板置顶
            var movedAfter = repository.GetPlates(20000)
                .Single(plate => plate.UniqNo == movedUniq);
            Assert.Equal(TargetPile, movedAfter.PileId);
            Assert.Equal(targetTopBefore + 1, movedAfter.LayerIndex);

            // HistoryMove 新增一条，ProgramType = SteelYard-3D，源 / 目标位置完整
            var history = repository.GetPlateById(movedUniq)!.MoveHistory;
            Assert.NotEmpty(history);
            var latest = history[0];
            Assert.Equal("SteelYard-3D", latest.ProgramType);
            Assert.Equal("A", latest.FromBay);
            Assert.Equal("01", latest.FromArea);
            Assert.Equal("01", latest.FromLocation);
            Assert.Equal("B", latest.ToBay);
            Assert.Equal("06", latest.ToArea);
            Assert.Equal("16", latest.ToLocation);

            // versionToken 必变（在库张数 + 最新移动时间 + 位置层号哈希）
            var tokenAfter = repository.GetSyncVersion().VersionToken;
            Assert.NotEqual(tokenBefore, tokenAfter);
        }
        finally
        {
            YardRepositoryFixture.DeleteDatabase(path);
        }
    }

    [Fact]
    public void MovePlate_WhenWriteBackDisabled_IsBlockedAndKeepsPosition()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steelyard3d_readonly_{Guid.NewGuid():N}.db");
        try
        {
            var repository = new SqliteYardRepository(path, new YardDatabaseOptions { AllowWriteBack = false });

            var plate = repository.GetPlates(20000).First(item => item.PileId == SourcePile);
            var outcome = repository.MovePlate(new MovePlateCommand
            {
                UniqNo = plate.UniqNo,
                ToBay = "B",
                ToArea = "06",
                ToLocation = "16",
            });

            Assert.False(outcome.Success);
            Assert.Equal(403, outcome.Code);
            Assert.Contains("AllowWriteBack", outcome.Message);
            Assert.Equal(SourcePile, repository.GetPlateById(plate.UniqNo)!.PileId);
        }
        finally
        {
            YardRepositoryFixture.DeleteDatabase(path);
        }
    }
}
