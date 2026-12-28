using KubaToolKit.Modules.SqlQueryBuilder.Models;
using System.ComponentModel;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Wraps one lexicon table for display -- just its own description and
// columns, grouped under a LexiconGroupViewModel by theme.
public sealed class LexiconTableRowViewModel
{
    public LexiconTableEntry Table { get; }

    public string Description => Table.Description;

    public string TableName => Table.Table;

    public List<LexiconColumnRowViewModel> Columns { get; }

    public LexiconTableRowViewModel(
        LexiconTableEntry table,
        List<LexiconColumnRowViewModel> columns)
    {
        Table = table;
        Columns = columns;
    }
}

// A LexiconColumnEntry plus its known value labels (if any), pulled from
// TableValueLabelsService and shown as a hover tooltip instead of an
// always-visible list -- keeps the column row's own title/description
// toggle (IsExpanded) to one short line when collapsed.
public sealed class LexiconColumnRowViewModel : INotifyPropertyChanged
{
    public string Name { get; }

    public string Description { get; }

    // Null when no value labels are known for this column -- the view
    // only attaches a ToolTip when this is non-null.
    public string? ValueLabelsTooltip { get; }

    private bool _isExpanded;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
            {
                return;
            }

            _isExpanded = value;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
        }
    }

    public LexiconColumnRowViewModel(
        string name,
        string description,
        string? valueLabelsTooltip)
    {
        Name = name;
        Description = description;
        ValueLabelsTooltip = valueLabelsTooltip;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

// One theme section in the Tables list (e.g. "Contrôle", "Topologie"),
// wrapping the rows that belong to it -- collapsible on its own, same
// chevron pattern as a column row's own IsExpanded.
public sealed class LexiconGroupViewModel : INotifyPropertyChanged
{
    public string Name { get; }

    public List<LexiconTableRowViewModel> Rows { get; }

    private bool _isExpanded = true;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value)
            {
                return;
            }

            _isExpanded = value;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
        }
    }

    public LexiconGroupViewModel(
        string name,
        List<LexiconTableRowViewModel> rows)
    {
        Name = name;
        Rows = rows;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
