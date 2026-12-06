using System.Text.Json;
using SteelYard3D.BLL;
using SteelYard3D.DAL;

var builder = WebApplication.CreateBuilder(args);

// 冻结 JSON 契约：camelCase 序列化；字典键保持原样（状态字符串需为 PascalCase 原文）。
builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.DictionaryKeyPolicy = null;
});

// 零配置单文件 SQLite：启动时在应用目录初始化数据库并完成确定性播种。
var dbFilePath = Path.Combine(AppContext.BaseDirectory, "steelyard3d.db");
builder.Services.AddSingleton<IYardRepository>(_ => new SqliteYardRepository(dbFilePath));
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