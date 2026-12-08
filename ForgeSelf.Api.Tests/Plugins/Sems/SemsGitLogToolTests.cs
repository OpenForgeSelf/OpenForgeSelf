using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.Sems;
using ForgeSelf.Api.Plugins.Sems.Services;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.Sems;

public class SemsGitLogToolTests
{
    [Fact]
    public async Task GitLog_UnregisteredRoot_ReturnsFailure()
    {
        var projects = new Mock<IProjectService>();
        projects.Setup(p => p.GetProjects()).Returns(new List<ProjectInfo>());

        var sc = new ServiceCollection();
        sc.AddSingleton(projects.Object);
        sc.AddSingleton(Mock.Of<IGitBranchService>());
        var services = sc.BuildServiceProvider();

        var tool = new SemsGitLogToolFunction("sems", services);
        var raw = await tool.ExecuteAsync(
            JsonSerializer.Serialize(new { root = "/tmp/not-registered-for-sems-test" }));

        using var doc = JsonDocument.Parse(raw);
        doc.RootElement.GetProperty("success").GetBoolean().Should().BeFalse();
        doc.RootElement.GetProperty("error").GetString().Should().Contain("未登记");
    }
}