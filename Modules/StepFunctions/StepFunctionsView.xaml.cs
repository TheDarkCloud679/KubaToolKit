using KubaToolKit.Modules.StepFunctions.Models;
using KubaToolKit.Shared.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using KubaToolKit.Shared.Windows;

namespace KubaToolKit.Modules.StepFunctions;

public partial class StepFunctionsView
    : UserControl
{
    private readonly StepFunctionsService _stepFunctionsService = new();
    private readonly ObservableCollection<StateMachineItem> _stateMachines = new();
    private string? _currentProfile;
    private CancellationTokenSource? _loadCancellation;

    private DataGridColumn? _sortColumn;
    private ListSortDirection _sortDirection = ListSortDirection.Ascending;

    public StepFunctionsView()
    {
        InitializeComponent();

        StateMachinesGrid.ItemsSource = _stateMachines;
    }

    public async Task
    OnProfileChanged(
        string? profile)
    {
        _currentProfile = profile;

        await RefreshAsync();
    }

    public async Task
    RefreshAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentProfile))
        {
            return;
        }

        try
        {
            LoadingProgressBar.Visibility =
                Visibility.Visible;

            RefreshButton.IsEnabled =
                false;

            _loadCancellation?.Cancel();

            _loadCancellation =
                new CancellationTokenSource();

            var stateMachines =
                await _stepFunctionsService.ListStateMachines(
                    _currentProfile,
                    _loadCancellation.Token);

            _stateMachines.Clear();

            foreach (var stateMachine in stateMachines)
            {
                _stateMachines.Add(stateMachine);
            }

            _ = Dispatcher.BeginInvoke(
                new Action(() => DataGridSortHelper.RefreshColumnWidths(StateMachinesGrid)),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
        catch (OperationCanceledException)
        {
            Logger.Debug("StepFunctionsView: refresh cancelled.");
        }
        catch (Exception ex)
        {
            if (AwsSsoService.IsSsoExpired(ex))
            {
                Logger.Debug("StepFunctionsView: SSO session expired, attempting reconnection.");

                var success =
                    await AwsSsoService.Login();

                if (success)
                {
                    await RefreshAsync();
                    return;
                }
            }

            Logger.Error(
                $"StepFunctionsView: refresh failed (profile '{_currentProfile}').",
                ex);

            AppMessageBox.Show(
                ex.ToString(),
                "Step Functions loading error");
        }
        finally
        {
            LoadingProgressBar.Visibility =
                Visibility.Collapsed;

            RefreshButton.IsEnabled =
                true;
        }
    }

    private async void
    RefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private void
    StateMachinesGrid_MouseDoubleClick(
        object sender,
        MouseButtonEventArgs e)
    {
        if (DataGridSortHelper.FindAncestor<DataGridColumnHeader>(e.OriginalSource as DependencyObject)
            is { } header)
        {
            DataGridSortHelper.SortByColumn(
                _stateMachines,
                StateMachinesGrid.Columns,
                header.Column,
                ref _sortColumn,
                ref _sortDirection);

            return;
        }

        if (StateMachinesGrid.SelectedItem is not StateMachineItem stateMachine
            || string.IsNullOrWhiteSpace(_currentProfile))
        {
            return;
        }

        // Deferred past the double-click's mouse-up: opening the window
        // synchronously while that input is still being processed lets
        // Windows mistake it for a drag on the new window, which
        // immediately minimizes it (a known WPF double-click gotcha).
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                var window =
                    new ExecutionsWindow(
                        _currentProfile,
                        stateMachine.Name,
                        stateMachine.Arn,
                        stateMachine.Type);

                window.Show();
            }));
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "Step Functions",
                Summary = "Browse state machines, their executions, and each execution's step history.",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "STATE MACHINES",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Type", Description = "STANDARD or EXPRESS." },
                            new() { Term = "Double-click", Description = "Opens that state machine's executions." }
                        }
                    },
                    new()
                    {
                        Heading = "EXECUTIONS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Status", Description = "Succeeded, failed, running..." },
                            new() { Term = "EXPRESS history", Description = "From CloudWatch Logs, last 7 days, needs logging enabled." },
                            new() { Term = "Double-click", Description = "Opens that execution's step events." }
                        }
                    },
                    new()
                    {
                        Heading = "EVENTS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Double-click", Description = "Opens that step's raw JSON (input/output/error)." }
                        }
                    }
                }
            });
    }
}
