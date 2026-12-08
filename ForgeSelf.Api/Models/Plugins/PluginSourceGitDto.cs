namespace ForgeSelf.Api.Models.Plugins;

/// <summary>插件源码仓库地址。拉取只动 src/，不替换已安装版本。</summary>
public class PluginSourceGitDto
{
    public string Url { get; set; } = string.Empty;

    /// <summary>清单 repositoryUrl，尚未保存时可用来预填。</summary>
    public string SuggestedUrl { get; set; } = string.Empty;

    public bool Cloned { get; set; }
}
