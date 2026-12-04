using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PlayState.App.ViewModels;

namespace PlayState.App.Views;

/// <summary>
/// Main workspace view code-behind: keyboard/mouse handling for event +
/// auto-cycle suggestion lists, saved-cycle save/delete, numeric timing
/// fields (Run speed / Period), graph full-screen toggle, and keeping the
/// simulator event log scrolled to the latest entry. Binds to `WorkspaceViewModel`.
/// </summary>
public partial class WorkspaceView : UserControl
{
    private INotifyCollectionChanged? _log;
    private GridLength[]? _workspaceRowHeights;
    private double[]? _workspaceRowMinHeights;
    private int _graphColumn;
    private int _graphColumnSpan;
    private bool _isGraphFullScreen;

    public WorkspaceView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace)
        {
            return;
        }

        _log = workspace.Simulator.Log;
        _log.CollectionChanged += OnLogChanged;
        FollowLatestEntry();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_log is not null)
        {
            _log.CollectionChanged -= OnLogChanged;
            _log = null;
        }
    }

    private void AddState_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace)
        {
            StateDialogs.Add(Window.GetWindow(this), workspace);
        }
    }

    private void EventTextBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace)
        {
            return;
        }

        if (e.Key == Key.Down && workspace.Simulator.IsEventSuggestionsOpen)
        {
            EventSuggestionList.Focus();
            if (EventSuggestionList.SelectedIndex < 0 && EventSuggestionList.Items.Count > 0)
            {
                EventSuggestionList.SelectedIndex = 0;
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (workspace.Simulator.IsEventSuggestionsOpen)
            {
                var suggestion = EventSuggestionList.SelectedItem as SimulatorEventSuggestion ??
                                 workspace.Simulator.EventSuggestions.FirstOrDefault(candidate =>
                                     string.Equals(candidate.EventName, EventTextBox.Text, StringComparison.OrdinalIgnoreCase)) ??
                                 workspace.Simulator.EventSuggestions.FirstOrDefault();
                if (suggestion is not null)
                {
                    SelectEventSuggestion(workspace, suggestion.EventName);
                }
                else if (workspace.Simulator.PostCommand.CanExecute(null))
                {
                    workspace.Simulator.PostCommand.Execute(null);
                }
            }
            else if (workspace.Simulator.PostCommand.CanExecute(null))
            {
                workspace.Simulator.PostCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape && workspace.Simulator.IsEventSuggestionsOpen)
        {
            workspace.Simulator.CloseEventSuggestions();
            e.Handled = true;
        }
    }

    private void EventSuggestionList_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace)
        {
            return;
        }

        if (e.Key == Key.Enter && EventSuggestionList.SelectedItem is SimulatorEventSuggestion suggestion)
        {
            SelectEventSuggestion(workspace, suggestion.EventName);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            workspace.Simulator.CloseEventSuggestions();
            EventTextBox.Focus();
            e.Handled = true;
        }
    }

    private void EventSuggestionList_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace &&
            EventSuggestionList.SelectedItem is SimulatorEventSuggestion suggestion)
        {
            SelectEventSuggestion(workspace, suggestion.EventName);
        }
    }

    private void SelectEventSuggestion(WorkspaceViewModel workspace, string eventName)
    {
        workspace.Simulator.SelectEventSuggestion(eventName);
        EventSuggestionList.SelectedIndex = -1;
        EventTextBox.Focus();
        EventTextBox.CaretIndex = EventTextBox.Text.Length;
    }

    private void ShowAllEvents_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace)
        {
            workspace.Simulator.ShowAllEventSuggestions();
            EventSuggestionList.SelectedIndex = EventSuggestionList.Items.Count > 0 ? 0 : -1;
            EventSuggestionList.Focus();
        }
    }

    private void CycleEventsTextBox_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace)
        {
            return;
        }

        if (e.Key == Key.Down && workspace.Simulator.IsCycleEventSuggestionsOpen)
        {
            CycleEventSuggestionList.Focus();
            if (CycleEventSuggestionList.SelectedIndex < 0 && CycleEventSuggestionList.Items.Count > 0)
            {
                CycleEventSuggestionList.SelectedIndex = 0;
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (workspace.Simulator.IsCycleEventSuggestionsOpen)
            {
                var separatorIndex = CycleEventsTextBox.Text.LastIndexOf(',');
                var query = (separatorIndex >= 0
                    ? CycleEventsTextBox.Text[(separatorIndex + 1)..]
                    : CycleEventsTextBox.Text).Trim();
                var suggestion = CycleEventSuggestionList.SelectedItem as SimulatorEventSuggestion ??
                                 workspace.Simulator.CycleEventSuggestions.FirstOrDefault(candidate =>
                                     string.Equals(candidate.EventName, query, StringComparison.OrdinalIgnoreCase)) ??
                                 workspace.Simulator.CycleEventSuggestions.FirstOrDefault();
                if (suggestion is not null)
                {
                    SelectCycleEventSuggestion(workspace, suggestion.EventName);
                }
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape && workspace.Simulator.IsCycleEventSuggestionsOpen)
        {
            workspace.Simulator.CloseCycleEventSuggestions();
            e.Handled = true;
        }
    }

    private void CycleEventSuggestionList_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace)
        {
            return;
        }

        if (e.Key == Key.Enter && CycleEventSuggestionList.SelectedItem is SimulatorEventSuggestion suggestion)
        {
            SelectCycleEventSuggestion(workspace, suggestion.EventName);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            workspace.Simulator.CloseCycleEventSuggestions();
            CycleEventsTextBox.Focus();
            e.Handled = true;
        }
    }

    private void CycleEventSuggestionList_OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace &&
            CycleEventSuggestionList.SelectedItem is SimulatorEventSuggestion suggestion)
        {
            SelectCycleEventSuggestion(workspace, suggestion.EventName);
        }
    }

    private void SelectCycleEventSuggestion(WorkspaceViewModel workspace, string eventName)
    {
        workspace.Simulator.SelectCycleEventSuggestion(eventName);
        CycleEventSuggestionList.SelectedIndex = -1;
        CycleEventsTextBox.Focus();
        CycleEventsTextBox.CaretIndex = CycleEventsTextBox.Text.Length;
    }

    private void ShowAllCycleEvents_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace)
        {
            workspace.Simulator.ShowAllCycleEventSuggestions();
            CycleEventSuggestionList.SelectedIndex = CycleEventSuggestionList.Items.Count > 0 ? 0 : -1;
            CycleEventSuggestionList.Focus();
        }
    }

    private void SaveEventCycle_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace ||
            !workspace.TryPrepareEventCycleForSave(out _, out var preview))
        {
            return;
        }

        var dialog = new EventCycleNameWindow(preview, workspace.SavedEventCycleNames.Select(cycle => cycle.Name).ToArray());
        var owner = Window.GetWindow(this);
        if (owner is not null)
        {
            dialog.Owner = owner;
        }

        if (dialog.ShowDialog() == true && dialog.Result is string name)
        {
            workspace.SaveEventCycle(name);
        }
    }

    private void DeleteSavedEventCycle_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not WorkspaceViewModel workspace)
        {
            return;
        }

        var label = workspace.SelectedSavedEventCycleName;
        if (string.IsNullOrWhiteSpace(label))
        {
            return;
        }

        var owner = Window.GetWindow(this);
        var answer = owner is null
            ? MessageBox.Show(
                $"Delete saved cycle '{label}'?",
                "PlayState",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning)
            : MessageBox.Show(
                owner,
                $"Delete saved cycle '{label}'?",
                "PlayState",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

        if (answer == MessageBoxResult.Yes)
        {
            workspace.DeleteSavedEventCycle(label);
        }
    }

    private void CycleEventsTextBox_OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is WorkspaceViewModel workspace && workspace.Simulator.IsAuto)
        {
            workspace.Simulator.IsAuto = false;
            workspace.Simulator.ReportStatus("Auto events paused while editing the cycle.");
        }
    }

    private void NumericValue_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox editor)
        {
            return;
        }

        editor.IsReadOnly = false;
        editor.Focus();
        editor.SelectAll();
        e.Handled = true;
    }

    private void NumericValue_OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox editor || editor.IsReadOnly)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            CommitNumericValue(editor);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            editor.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            editor.IsReadOnly = true;
            e.Handled = true;
        }
    }

    private void NumericValue_OnLostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { IsReadOnly: false } editor)
        {
            CommitNumericValue(editor);
        }
    }

    private void CommitNumericValue(TextBox editor)
    {
        if (DataContext is WorkspaceViewModel workspace && editor.Tag is string valueName)
        {
            if (!int.TryParse(editor.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var value))
            {
                workspace.Simulator.ReportStatus("Enter a whole number for the timing value.");
            }
            else
            {
                switch (valueName)
                {
                    case "Speed":
                        workspace.Simulator.SpeedMs = Math.Clamp(value, 100, 3000);
                        if (value is < 100 or > 3000)
                        {
                            workspace.Simulator.ReportStatus("Run speed must be between 100 and 3000 ms.");
                        }

                        break;
                    case "Period":
                        workspace.Simulator.PeriodMs = Math.Clamp(value, 100, 5000);
                        if (value is < 100 or > 5000)
                        {
                            workspace.Simulator.ReportStatus("Period must be between 100 and 5000 ms.");
                        }

                        break;
                }
            }
        }

        editor.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
        editor.IsReadOnly = true;
    }

    private void GraphFullScreen_OnClick(object sender, RoutedEventArgs e) =>
        ToggleGraphFullScreen();

    private void WorkspaceView_OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape || !_isGraphFullScreen)
        {
            return;
        }

        ToggleGraphFullScreen();
        e.Handled = true;
    }

    private void ToggleGraphFullScreen()
    {
        if (!_isGraphFullScreen)
        {
            _workspaceRowHeights = WorkspaceLayout.RowDefinitions
                .Select(row => row.Height)
                .ToArray();
            _workspaceRowMinHeights = WorkspaceLayout.RowDefinitions
                .Select(row => row.MinHeight)
                .ToArray();
            _graphColumn = Grid.GetColumn(GraphPanel);
            _graphColumnSpan = Grid.GetColumnSpan(GraphPanel);

            WorkspaceWarnings.Visibility = Visibility.Collapsed;
            WorkspaceToolbar.Visibility = Visibility.Collapsed;
            DslEditorPanel.Visibility = Visibility.Collapsed;
            EditorGraphSplitter.Visibility = Visibility.Collapsed;
            SimulatorSplitter.Visibility = Visibility.Collapsed;
            SimulatorPanel.Visibility = Visibility.Collapsed;
            for (var index = 0; index < WorkspaceLayout.RowDefinitions.Count; index++)
            {
                var row = WorkspaceLayout.RowDefinitions[index];
                row.MinHeight = 0;
                row.Height = index == 2
                    ? new GridLength(1, GridUnitType.Star)
                    : new GridLength(0);
            }

            Grid.SetColumn(GraphPanel, 0);
            Grid.SetColumnSpan(GraphPanel, 3);
            GraphFullScreenButton.Content = FindResource("LucideCollapseGeometry");
            GraphFullScreenButton.ToolTip = "Restore the workspace layout (Esc)";
            AutomationProperties.SetName(GraphFullScreenButton, "Restore workspace layout");
            _isGraphFullScreen = true;
            return;
        }

        if (_workspaceRowHeights is not null && _workspaceRowMinHeights is not null)
        {
            for (var index = 0; index < _workspaceRowHeights.Length; index++)
            {
                WorkspaceLayout.RowDefinitions[index].Height = _workspaceRowHeights[index];
                WorkspaceLayout.RowDefinitions[index].MinHeight = _workspaceRowMinHeights[index];
            }
        }

        Grid.SetColumn(GraphPanel, _graphColumn);
        Grid.SetColumnSpan(GraphPanel, _graphColumnSpan);
        WorkspaceWarnings.Visibility = Visibility.Visible;
        WorkspaceToolbar.Visibility = Visibility.Visible;
        DslEditorPanel.Visibility = Visibility.Visible;
        EditorGraphSplitter.Visibility = Visibility.Visible;
        SimulatorSplitter.Visibility = Visibility.Visible;
        SimulatorPanel.Visibility = Visibility.Visible;
        GraphFullScreenButton.Content = FindResource("LucideExpandGeometry");
        GraphFullScreenButton.ToolTip = "Expand the graph to full screen";
        AutomationProperties.SetName(GraphFullScreenButton, "Expand graph to full screen");
        _workspaceRowHeights = null;
        _workspaceRowMinHeights = null;
        _isGraphFullScreen = false;
    }

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        FollowLatestEntry();
    }

    private void FollowLatestEntry()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (SimulatorLogList.Items.Count > 0)
            {
                SimulatorLogList.ScrollIntoView(SimulatorLogList.Items[SimulatorLogList.Items.Count - 1]);
            }
        });
    }
}
