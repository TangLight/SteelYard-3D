namespace SteelYard3D.Entity;

/// <summary>移垛写回结果（业务码 + 中文提示 + 位置信息）。</summary>
public class MovePlateOutcome
{
    public bool Success { get; set; }

    /// <summary>业务状态码：200 成功，403 只读拦截，404 未找到，409 位置相同/冲突，400 参数错误，500 数据库错误。</summary>
    public int Code { get; set; } = 200;

    public string Message { get; set; } = string.Empty;

    public string UniqNo { get; set; } = string.Empty;

    public string FromPosition { get; set; } = string.Empty;

    public string ToPosition { get; set; } = string.Empty;

    public int ToLayer { get; set; }

    public static MovePlateOutcome Ok(string uniqNo, string fromPosition, string toPosition, int toLayer, string message) => new()
    {
        Success = true,
        Code = 200,
        Message = message,
        UniqNo = uniqNo,
        FromPosition = fromPosition,
        ToPosition = toPosition,
        ToLayer = toLayer,
    };

    public static MovePlateOutcome Fail(int code, string message, string uniqNo = "", string fromPosition = "", string toPosition = "") => new()
    {
        Success = false,
        Code = code,
        Message = message,
        UniqNo = uniqNo,
        FromPosition = fromPosition,
        ToPosition = toPosition,
        ToLayer = 0,
    };
}
