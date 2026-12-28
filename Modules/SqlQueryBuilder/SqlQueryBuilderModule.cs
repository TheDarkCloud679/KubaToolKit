using KubaToolKit.Infrastructure;
using System.Windows.Controls;

namespace KubaToolKit.Modules.SqlQueryBuilder;

public class SqlQueryBuilderModule : IToolModule
{
    public SqlQueryBuilderView TypedView { get; } = new();

    public string Name => "SQL Builder";

    public UserControl View => TypedView;
}
