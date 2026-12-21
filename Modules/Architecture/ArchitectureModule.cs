using KubaToolKit.Infrastructure;
using System.Windows.Controls;

namespace KubaToolKit.Modules.Architecture;

public class ArchitectureModule : IToolModule
{
    public ArchitectureView TypedView { get; } = new();

    public string Name => "Architecture";

    public UserControl View => TypedView;
}
