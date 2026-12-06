using System.Text.Json;
using SteelYard3D.BLL;
using SteelYard3D.DAL;

var builder = WebApplication.CreateBuilder(args);

// 公司电脑只需放置一个不被 Git 跟踪的 appsettings.Local.json，即可覆盖默认配置（含 SQL Server 连接串与三库库名）。
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// 冻结 JSON 契约：camelCase 序列化；字典键保持原样（状态字符串需为 PascalCase 原文）。
builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.DictionaryKeyPolicy = null;
});

// 可配置多库数据源：Provider=DemoSqlite（本地零配置）或 SqlServer（公司三库实时联动）。
// 库名与连接串全部由配置决定：SteelBOM / ASSBasic 连接串留空时复用 SteelManagement 做同实例跨库查询。
var databaseOptions = YardDatabaseOptions.FromConfiguration(builder.Configuration);
var sqliteDbFilePath = Path.Combine(AppContext.BaseDirectory, "steelyard3d.db");

builder.Services.AddSingleton(databaseOptions);
builder.Services.AddSingleton<IYardRepository>(provider =>
{
    if (databaseOptions.IsSqlServer)
    {
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("SteelYard3D.Startup");
        if (SqlServerYardRepository.CanConnect(databaseOptions))
        {
            logger.LogInformation("已启用 SqlServer 实时数据源：{Summary}", databaseOptions.DatabaseSummary);
            return new SqlServerYardRepository(databaseOptions);
        }

        logger.LogWarning("SqlServer 连接不可用，已自动降级为本地 DemoSqlite 演示库，请检查 appsettings.Local.json 的连接串与库名配置。");
    }

    return new SqliteYardRepository(sqliteDbFilePath, databaseOptions);
});

// 业务服务（单例，复用仓储内存缓存）。
builder.Services.AddSingleton<YardSer>();
builder.Services.AddSingleton<PlateSer>();

// 本地开发全放开 CORS 供 Vite 前端联调。
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.MapControllers();

app.Run();
