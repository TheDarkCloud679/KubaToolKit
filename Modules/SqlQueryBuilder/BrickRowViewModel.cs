using KubaToolKit.Modules.SqlQueryBuilder.Models;
using System.ComponentModel;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Wraps one catalog brick with the UI-only state a checkbox and its
// parameter text boxes need -- IsSelected raises PropertyChanged because the
// parameter inputs' own Visibility binding (same DataTemplate) needs to
// react when it flips, not just push a value into it.
public sealed class BrickRowViewModel : INotifyPropertyChanged
{
    public QueryBrickDefinition Brick { get; }

    public string Name => Brick.Name;

    public string DataType => Brick.DataType;

    public bool IsGenerated => Brick.IsGenerated;

    public List<ParameterInputViewModel> ParameterInputs { get; }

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

    public BrickRowViewModel(
        QueryBrickDefinition brick)
    {
        Brick = brick;

        ParameterInputs =
            brick.Parameters
                .Select(p => new ParameterInputViewModel(p))
                .ToList();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class ParameterInputViewModel
{
    public BrickParameterDefinition Parameter { get; }

    public string Label => Parameter.Label;

    public string Example => Parameter.Example;

    public string Value { get; set; } = "";

    public ParameterInputViewModel(
        BrickParameterDefinition parameter)
    {
        Parameter = parameter;
    }
}
