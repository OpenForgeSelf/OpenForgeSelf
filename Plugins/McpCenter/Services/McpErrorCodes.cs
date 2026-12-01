namespace ForgeSelf.Api.Plugins.McpCenter.Services;

/// <summary>
/// McpCenter 错误码单源（v2.10.0，面板 #103）：统一信封的 <c>code</c> 字段取值仅出自本类，
/// 防散落字符串漂移。信封形状：<c>{success:false, error:"&lt;message&gt;", code:"&lt;CODE&gt;", details:{...}}</c>——
/// <c>error</c> 保持字符串（兼容期，老消费方按文本读取不破），<c>code/details</c> 为新增结构化字段。
/// </summary>
public static class McpErrorCodes
{
    /// <summary>入参形状错误：tool 为空 / 坏 JSON / parameters 非对象等。</summary>
    public const string InvalidInput = "INVALID_INPUT";

    /// <summary>universal_tool 试图调用自身（防递归）。</summary>
    public const string SelfReference = "SELF_REFERENCE";

    /// <summary>目标工具不存在（宿主注册表 / 外部服务器工具清单均无此名）。</summary>
    public const string ToolNotFound = "TOOL_NOT_FOUND";

    /// <summary>软依赖未就绪：IToolRegistry 未注册到插件上下文。</summary>
    public const string RegistryUnavailable = "REGISTRY_UNAVAILABLE";

    /// <summary>宿主侧目标工具执行失败（含宿主返回的任何失败负载归一化）。</summary>
    public const string ExecutionFailed = "EXECUTION_FAILED";

    /// <summary>外部 MCP 服务器未连接（需先在 MCP 中心连接）。</summary>
    public const string ServerUnavailable = "SERVER_UNAVAILABLE";

    /// <summary>外部 MCP 服务器配置不存在（id 拼错 / 已删除）。</summary>
    public const string ServerNotFound = "SERVER_NOT_FOUND";

    /// <summary>外部 MCP 调用失败（传输/协议层异常，无更细码时的兜底）。</summary>
    public const string ExternalCallFailed = "EXTERNAL_CALL_FAILED";

    /// <summary>外部工具执行返回 isError（业务失败；区别于传输层异常）。</summary>
    public const string ExternalExecutionFailed = "EXTERNAL_EXECUTION_FAILED";

    /// <summary>熔断打开期 fast-fail（连续失败达到阈值，冷却未结束）。</summary>
    public const string CircuitOpen = "CIRCUIT_OPEN";

    /// <summary>McpCenter 网关自身内部错误（转发器未预期异常兜底）。</summary>
    public const string InternalError = "INTERNAL_ERROR";
}
