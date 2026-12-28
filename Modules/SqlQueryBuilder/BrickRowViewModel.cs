using KubaToolKit.Modules.SqlQueryBuilder.Models;
using System.ComponentModel;

namespace KubaToolKit.Modules.SqlQueryBuilder;

// Wraps one catalog brick with the UI-only state a checkbox, its parameter
// text boxes or its options picker need. IsSelected raises PropertyChanged
// for several derived properties too, since the DataTemplate's parameter-
// inputs list and options picker both key their Visibility off it, not just
// push a value into it.
public sealed class BrickRowViewModel : INotifyPropertyChanged
{
    public QueryBrickDefinition Brick { get; }

    public string Name => Brick.Name;

    public string DataType => Brick.DataType;

    public bool IsGenerated => Brick.IsGenerated;

    public List<ParameterInputViewModel> ParameterInputs { get; }

    public bool HasOptions => Brick.Options is { Count: > 0 };

    public List<BrickOptionDefinition> Options => Brick.Options ?? new();

    public BrickOptionDefinition? SelectedOption { get; set; }

    public bool ShowParameterInputs => IsSelected && !HasOptions;

    public bool ShowOptionsPicker => IsSelected && HasOptions;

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
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowParameterInputs)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowOptionsPicker)));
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

        SelectedOption = Options.FirstOrDefault();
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
