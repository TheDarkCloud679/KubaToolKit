using KubaToolKit.Infrastructure;
using System.Windows.Controls;

namespace KubaToolKit.Modules.Interpreter;

public class InterpreterModule : IToolModule
{
    public InterpreterView TypedView { get; } = new();

    public string Name => "Interpreter";

    public UserControl View => TypedView;
}
