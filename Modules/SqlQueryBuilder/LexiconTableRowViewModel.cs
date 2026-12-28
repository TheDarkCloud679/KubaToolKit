using KubaToolKit.Modules.SqlQueryBuilder.Models;
using System.ComponentModel;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Wraps one lexicon table with the UI-only state its "inclure dans la
// jointure" checkbox and join-type picker need, plus its links resolved to
// a readable summary (the raw LexiconLinkEntry only has the target's Id).
public sealed class LexiconTableRowViewModel : INotifyPropertyChanged
{
    public LexiconTableEntry Table { get; }

    public string Description => Table.Description;

    public string TableName => Table.Table;

    public List<LexiconColumnRowViewModel> Columns { get; }

    public List<LinkDisplayViewModel> Links { get; }

    public bool HasLinks => Links.Count > 0;

    public List<JoinTypeOption> JoinTypeOptions => JoinTypeOption.All;

    public JoinTypeOption SelectedJoinType { get; set; } = JoinTypeOption.All[0];

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
            {
                return;
            }

            _isSelected = value;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    // Set by the view whenever the checked order changes -- true for every
    // selected table except the first (which is the base FROM table and
    // needs no join type of its own).
    private bool _showJoinTypePicker;

    public bool ShowJoinTypePicker
    {
        get => _showJoinTypePicker;
        set
        {
            if (_showJoinTypePicker == value)
            {
                return;
            }

            _showJoinTypePicker = value;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowJoinTypePicker)));
        }
    }

    public LexiconTableRowViewModel(
        LexiconTableEntry table,
        List<LexiconColumnRowViewModel> columns,
        List<LinkDisplayViewModel> links)
    {
        Table = table;
        Columns = columns;
        Links = links;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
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

// A LexiconLinkEntry resolved against the catalog's other tables, so the UI
// can show a readable "→ <description>" instead of a bare target Id.
public sealed class LinkDisplayViewModel
{
    public string TargetDescription { get; set; } = "";

    public string On { get; set; } = "";

    public string LinkDescription { get; set; } = "";

    public bool ConfirmedForeignKey { get; set; }

    public string Summary =>
        ConfirmedForeignKey
            ? $"\u2192 {TargetDescription} ({On})"
            : $"\u2192 {TargetDescription} ({On}) -- lien non d\u00e9clar\u00e9, par convention de nommage";
}

// One theme section in the Tables list (e.g. "Contrôle", "Topologie"),
// wrapping the rows that belong to it. IsAllSelected is a read-only,
// computed tri-state reflecting the rows' own IsSelected -- the view's
// group checkbox is OneWay-bound to it and toggles rows itself via its
// Click handler (see SqlQueryBuilderView.xaml.cs), rather than relying on
// WPF's own three-state click cycling, which would let a click land on
// "indeterminate" -- a state only ever meant to be computed, never set by
// the user directly.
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

    private bool? _isAllSelected;

    public bool? IsAllSelected
    {
        get => _isAllSelected;
        private set
        {
            if (_isAllSelected == value)
            {
                return;
            }

            _isAllSelected = value;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAllSelected)));
        }
    }

    public LexiconGroupViewModel(
        string name,
        List<LexiconTableRowViewModel> rows)
    {
        Name = name;
        Rows = rows;

        foreach (var row in rows)
        {
            row.PropertyChanged += Row_PropertyChanged;
        }

        RefreshIsAllSelected();
    }

    private void
    Row_PropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LexiconTableRowViewModel.IsSelected))
        {
            RefreshIsAllSelected();
        }
    }

    private void
    RefreshIsAllSelected()
    {
        var selectedCount = Rows.Count(r => r.IsSelected);

        IsAllSelected =
            selectedCount == 0 ? false :
            selectedCount == Rows.Count ? true :
            null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class JoinTypeOption
{
    public string Label { get; }

    public JoinComposer.JoinType Type { get; }

    public JoinTypeOption(
        string label,
        JoinComposer.JoinType type)
    {
        Label = label;
        Type = type;
    }

    public static readonly List<JoinTypeOption> All =
        new()
        {
            new JoinTypeOption("INNER JOIN", JoinComposer.JoinType.Inner),
            new JoinTypeOption("LEFT JOIN", JoinComposer.JoinType.Left),
            new JoinTypeOption("RIGHT JOIN", JoinComposer.JoinType.Right),
            new JoinTypeOption("FULL JOIN", JoinComposer.JoinType.Full),
        };
}
