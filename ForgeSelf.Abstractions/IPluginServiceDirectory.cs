namespace ForgeSelf.Abstractions;

/// <summary>
/// 插件服务的实时解析口。宿主在进程启动时把插件服务类型转发进自己的容器，
/// 键是当时那个程序集里的 <see cref="Type"/>。热重载换了新程序集后，同名接口是另一个 Type，
/// 宿主容器里没有这条注册。<see cref="Resolve"/> 查的是当前挂载的索引，重载后仍对得上。
/// </summary>
public interface IPluginServiceDirectory
{
    /// <summary>按当前挂载的类型身份解析插件服务；未挂载或子容器尚未构建时返回 null。</summary>
    object? Resolve(Type serviceType);
}
