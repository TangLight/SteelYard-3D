using SteelYard3D.BLL;
using SteelYard3D.DAL;

namespace SteelYard3D.Tests;

/// <summary>
/// 测试夹具：在系统临时目录创建一次性 SQLite 库（自动初始化并播种），
/// 整个测试集合共享同一份内存缓存，避免重复播种 10000 张钢板。
/// </summary>
public sealed class YardRepositoryFixture : IDisposable
{
    public YardRepositoryFixture()
    {
        DatabasePath = Path.Combine(Path.GetTempPath(), $"steelyard3d_tests_{Guid.NewGuid():N}.db");
        Repository = new SqliteYardRepository(DatabasePath);
        YardSer = new YardSer(Repository);
        PlateSer = new PlateSer(Repository);
    }

    public string DatabasePath { get; }

    public SqliteYardRepository Repository { get; }

    public YardSer YardSer { get; }

    public PlateSer PlateSer { get; }

    public static void DeleteDatabase(string path)
    {
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var candidate = path + suffix;
            try
            {
                if (File.Exists(candidate))
                {
                    File.Delete(candidate);
                }
            }
            catch (IOException)
            {
                // 临时文件删除失败不影响测试正确性
            }
        }
    }

    public void Dispose() => DeleteDatabase(DatabasePath);
}

[CollectionDefinition("YardData")]
public class YardDataCollection : ICollectionFixture<YardRepositoryFixture>
{
}