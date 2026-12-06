using System.Text.Json.Serialization;

namespace SteelYard3D.Api.ResponseModels;

/// <summary>
/// 统一响应包装（与 frontend/src/types/yard.ts 的 ApiResult&lt;T&gt; 一致）。
/// total / message 为 null 时不输出，便于区分列表接口（含 total）与对象接口。
/// </summary>
public class ApiResult<T>
{
    public int Code { get; set; } = 200;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Total { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; set; }

    public T? Data { get; set; }

    public static ApiResult<T> Ok(T data, int? total = null) => new() { Code = 200, Data = data, Total = total };

    public static ApiResult<T> Fail(int code, string message) =>
        new() { Code = code, Message = message, Data = default };
}