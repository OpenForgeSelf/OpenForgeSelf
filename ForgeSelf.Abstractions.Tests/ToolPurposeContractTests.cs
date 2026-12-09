using System.Text.Json;
using ForgeSelf.Abstractions;
using Xunit;

namespace ForgeSelf.Abstractions.Tests;

/// <summary>
/// 工具调用目的参数（_purpose）单源契约测试（2026-12-09 审计增强）：
/// 注入不破坏原 schema、提取剥离成对成立——两个消费方（AIAgent 循环 / McpCenter 网关）都走本类，行为必须一致。
/// </summary>
public class ToolPurposeContractTests
{
    // ---- InjectSchema ----

    [Fact]
    public void InjectSchema_AddsOptionalPurposeProperty()
    {
        const string schema = """{"type":"object","properties":{"path":{"type":"string"}},"required":["path"]}""";

        var injected = ToolPurpose.InjectSchema(schema);

        using var doc = JsonDocument.Parse(injected);
        var props = doc.RootElement.GetProperty("properties");
        Assert.True(props.TryGetProperty(ToolPurpose.Key, out var purpose));
        Assert.Equal("string", purpose.GetProperty("type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(purpose.GetProperty("description").GetString()));
        // 不改变 required（可选参数）
        Assert.Equal(1, doc.RootElement.GetProperty("required").GetArrayLength());
    }

    [Fact]
    public void InjectSchema_WithoutProperties_CreatesProperties()
    {
        var injected = ToolPurpose.InjectSchema("""{"type":"object"}""");

        using var doc = JsonDocument.Parse(injected);
        Assert.True(doc.RootElement.GetProperty("properties").TryGetProperty(ToolPurpose.Key, out _));
    }

    [Fact]
    public void InjectSchema_ExistingPurposeKey_NotOverwritten()
    {
        // 工具自带同名参数属业务参数：注入方让位
        const string schema = """{"type":"object","properties":{"_purpose":{"type":"string","description":"业务"}}}""";

        Assert.Equal(schema, ToolPurpose.InjectSchema(schema));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("[1,2,3]")]
    public void InjectSchema_InvalidOrNonObject_ReturnsOriginal(string schema)
    {
        Assert.Equal(schema, ToolPurpose.InjectSchema(schema));
    }

    [Fact]
    public void InjectSchema_Null_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, ToolPurpose.InjectSchema(null));
    }

    // ---- Extract ----

    [Fact]
    public void Extract_TopLevelPurpose_StrippedAndReturned()
    {
        var (args, purpose) = ToolPurpose.Extract("""{"path":"a.txt","_purpose":"写入配置文件"}""");

        Assert.Equal("写入配置文件", purpose);
        using var doc = JsonDocument.Parse(args);
        Assert.Equal("a.txt", doc.RootElement.GetProperty("path").GetString());
        Assert.False(doc.RootElement.TryGetProperty(ToolPurpose.Key, out _));
    }

    [Fact]
    public void Extract_NoPurpose_ReturnsOriginalAndNull()
    {
        const string args = """{"path":"a.txt"}""";

        var (clean, purpose) = ToolPurpose.Extract(args);

        Assert.Null(purpose);
        Assert.Equal(args, clean);
    }

    [Fact]
    public void Extract_NonStringValue_PurposeNull_ButKeyStripped()
    {
        // 值非字符串视为未声明目的，不猜；键仍剥离（不透传给目标工具）
        var (clean, purpose) = ToolPurpose.Extract("""{"_purpose":123,"path":"a.txt"}""");

        Assert.Null(purpose);
        using var doc = JsonDocument.Parse(clean);
        Assert.False(doc.RootElement.TryGetProperty(ToolPurpose.Key, out _));
    }

    [Fact]
    public void Extract_LongPurpose_TruncatedTo200()
    {
        var longPurpose = new string('长', 300);
        var (args, purpose) = ToolPurpose.Extract("{\"" + ToolPurpose.Key + "\":\"" + longPurpose + "\"}");

        Assert.Equal(200, purpose!.Length);
        Assert.NotNull(args);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("[1,2]")]
    public void Extract_InvalidOrNonObject_ReturnsOriginalAndNull(string args)
    {
        var (clean, purpose) = ToolPurpose.Extract(args);

        Assert.Null(purpose);
        Assert.Equal(args, clean);
    }

    // ---- 往返：注入后的 schema 声明了 _purpose，Extract 后入参对目标工具 schema 守卫不再误报 ----

    [Fact]
    public void RoundTrip_InjectedKeyMatchesExtractedKey()
    {
        var injected = ToolPurpose.InjectSchema("""{"type":"object","properties":{"path":{"type":"string"}}}""");

        using var doc = JsonDocument.Parse(injected);
        Assert.True(doc.RootElement.GetProperty("properties").TryGetProperty(ToolPurpose.Key, out _));

        var (clean, purpose) = ToolPurpose.Extract($$"""{"path":"a.txt","{{ToolPurpose.Key}}":"目的"}""");
        Assert.Equal("目的", purpose);
        Assert.DoesNotContain(ToolPurpose.Key, clean);
    }
}
