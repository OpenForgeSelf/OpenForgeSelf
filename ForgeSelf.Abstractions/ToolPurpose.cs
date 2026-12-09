using System.Text.Json;
using System.Text.Json.Nodes;

namespace ForgeSelf.Abstractions;

/// <summary>
/// 工具调用目的参数（<c>_purpose</c>）单源（2026-12-09 审计增强）：
/// 所有工具的参数 schema 统一注入可选 <c>_purpose</c>（一句话目的），供模型/调用方声明
/// 「为什么调这个工具」；执行前从入参剥离转存（不透传给目标工具、不触发参数守卫 dropped 告警），
/// 原样入参随 <c>tool/call</c> 日志落库、剥离目的进投影轨迹 —— 审计回看时既有参数也有目的。
/// 注入点：AIAgent 循环（MafTaskLoopAgent → RegistryToolFunction）与 McpCenter 网关
/// （universal_tool 定义 + list_tools 枚举出口）；提取点：两处执行入口，均走本类单源，防行为分叉。
/// </summary>
public static class ToolPurpose
{
    /// <summary>目的参数键（下划线前缀与业务参数键空间隔离，避免撞名）。</summary>
    public const string Key = "_purpose";

    /// <summary>注入进 schema 的属性描述（与 universal_tool 顶层定义同源措辞）。</summary>
    public const string PropertyDescription = "可选：本次调用的一句话目的，用于审计追溯（不会传给工具本身）";

    /// <summary>
    /// 向工具参数 schema（JSON 字符串）的 properties 注入可选 <c>_purpose</c> 属性。
    /// schema 为空/非法/非对象/properties 非对象时原文返回——注入失败不阻塞工具暴露（守卫口径：宁缺勿坏）。
    /// 已有 <c>_purpose</c> 声明时不覆盖（工具自带同名参数属业务参数，注入方让位）。
    /// </summary>
    public static string InjectSchema(string? schemaJson)
    {
        if (string.IsNullOrWhiteSpace(schemaJson)) return schemaJson ?? string.Empty;

        try
        {
            if (JsonNode.Parse(schemaJson) is not JsonObject root) return schemaJson;
            if (root.TryGetPropertyValue(Key, out _)) return schemaJson; // 顶层已有同名键：不碰

            // properties 缺失则建；存在但非对象则放弃注入（不硬改工具 schema 形状）
            if (root["properties"] is not JsonObject props)
            {
                if (root.ContainsKey("properties")) return schemaJson;
                props = new JsonObject();
                root["properties"] = props;
            }

            // properties 已有同名键（工具自带业务参数）：注入方让位，不覆盖
            if (props.ContainsKey(Key)) return schemaJson;

            props[Key] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = PropertyDescription
            };
            return root.ToJsonString(ForgeJson.Default);
        }
        catch (JsonException)
        {
            return schemaJson; // schema 本身坏了：原样透传，不因注入引入新故障面
        }
    }

    /// <summary>
    /// 从入参 JSON 顶层剥离 <c>_purpose</c>，返回（剥离后参数原文, 目的）。
    /// 无键/非字符串值/入参非对象 → 原文返回 + 目的 null（值非字符串视为未声明，不猜）。
    /// 目的截断到 200 字符（一句话目的，防异常超长载荷污染审计轨迹）。
    /// </summary>
    public static (string ArgsJson, string? Purpose) Extract(string? argsJson)
    {
        if (string.IsNullOrWhiteSpace(argsJson)) return (argsJson ?? string.Empty, null);

        try
        {
            if (JsonNode.Parse(argsJson) is not JsonObject obj || !obj.ContainsKey(Key))
            {
                return (argsJson, null);
            }

            var purpose = obj[Key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s)
                ? s.Trim()
                : null;
            obj.Remove(Key);
            if (purpose is { Length: > 200 }) purpose = purpose[..200];

            return (obj.ToJsonString(ForgeJson.Default), purpose);
        }
        catch (JsonException)
        {
            return (argsJson, null); // 入参解析失败：原样透传给既有的错误路径，不在这里拦截
        }
    }
}
