using SteelYard3D.DAL;
using SteelYard3D.Entity;

namespace SteelYard3D.Tests;

/// <summary>测试临时 SQLite 库的零配置初始化与确定性播种。</summary>
[Collection("YardData")]
public class DatabaseInitializationTests
{
    [Fact]
    public void EnsureInitialized_CreatesSingleFileDatabaseWithSeedData()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steelyard3d_init_{Guid.NewGuid():N}.db");
        try
        {
            YardDbInitializer.EnsureInitialized(path);
            Assert.True(File.Exists(path), "应在应用目录自动创建单文件 SQLite 数据库");

            var repository = new SqliteYardRepository(path);
            Assert.Equal(192, repository.GetPiles().Count);
            Assert.Equal(10000, repository.TotalPlateCount);
            Assert.Equal("PL-00001", repository.GetPlates(1)[0].PlateId);
        }
        finally
        {
            YardRepositoryFixture.DeleteDatabase(path);
        }
    }

    [Fact]
    public void EnsureInitialized_IsIdempotent_WhenReopened()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steelyard3d_idem_{Guid.NewGuid():N}.db");
        try
        {
            YardDbInitializer.EnsureInitialized(path);
            var first = new SqliteYardRepository(path);
            var second = new SqliteYardRepository(path);

            Assert.Equal(10000, second.TotalPlateCount);
            Assert.Equal(
                first.GetPlates(2000).Select(plate => plate.PlateId),
                second.GetPlates(2000).Select(plate => plate.PlateId));
        }
        finally
        {
            YardRepositoryFixture.DeleteDatabase(path);
        }
    }

    [Fact]
    public void SeedGenerator_WithFixedSeed_IsDeterministic()
    {
        var piles = YardCatalog.BuildPiles();
        var first = PlateSeedGenerator.Generate(piles);
        var second = PlateSeedGenerator.Generate(piles);

        Assert.Equal(10000, first.Count);
        for (var i = 0; i < first.Count; i += 499)
        {
            Assert.Equal(first[i].PlateId, second[i].PlateId);
            Assert.Equal(first[i].PileId, second[i].PileId);
            Assert.Equal(first[i].ThicknessMm, second[i].ThicknessMm);
            Assert.Equal(first[i].PosY, second[i].PosY);
        }
    }
}