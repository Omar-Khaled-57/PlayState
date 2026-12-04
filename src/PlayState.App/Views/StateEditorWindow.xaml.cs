using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PlayState.Core.Editing;
using PlayState.Core.Models;

namespace PlayState.App.Views;

public sealed record StateEditResult(StateEdit Edit, string? Color);

public partial class StateEditorWindow : Window
{
    private static readonly Regex NamePattern = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    private readonly HashSet<string> _takenNames;
    private readonly List<string> _connectionTargets;
    private readonly List<ConnectionRow> _connections = new();

    public StateEditorWindow(
        StateDefinition? state,
        bool isInitial,
        string? color,
        IReadOnlyCollection<string> existingNames,
        IReadOnlyList<StateTransitionEdit>? transitions = null)
    {
        InitializeComponent();

        var workArea = SystemParameters.WorkArea;
        MaxHeight = Math.Max(320, workArea.Height - 48);
        MaxWidth = Math.Max(320, workArea.Width - 48);
        Width = Math.Min(Width, MaxWidth);

        _takenNames = new HashSet<string>(existingNames, StringComparer.Ordinal);
        _connectionTargets = existingNames.ToList();

        ConnectionsSection.Visibility = Visibility.Visible;
        foreach (var transition in transitions ?? Array.Empty<StateTransitionEdit>())
        {
            AddConnection(transition);
        }

        DialogTitle.Text = state is null ? "Create a state" : "Edit state";
        EyebrowText.Text = state is null ? "MACHINE DESIGN" : "STATE SETTINGS";
        NameBox.Text = state?.Name ?? NextAvailableName();
        DescriptionBox.Text = state?.Description ?? string.Empty;
        EntryActionsBox.Text = string.Join(Environment.NewLine, state?.EntryActions ?? Array.Empty<string>());
        ExitActionsBox.Text = string.Join(Environment.NewLine, state?.ExitActions ?? Array.Empty<string>());
        InitialCheck.IsChecked = isInitial;
        if (state is not null && isInitial)
        {
            // Demoting the initial state would leave the machine without a
            // starting point. Promote another state instead.
            InitialCheck.IsEnabled = false;
            InitialCheck.ToolTip = "Choose another state to change the initial state.";
        }

        IReadOnlyList<StateColorOption> colorOptions = StateColorPalette.Options;
        if (!string.IsNullOrWhiteSpace(color) &&
            !colorOptions.Any(option => string.Equals(option.Hex, color, StringComparison.OrdinalIgnoreCase)))
        {
            // Keep colours that came from imported JSON or older palettes
            // instead of silently resetting them to the theme default.
            colorOptions = new[] { new StateColorOption("Custom", color) }
                .Concat(colorOptions)
                .ToArray();
        }

        ColorBox.ItemsSource = colorOptions;
        ColorBox.SelectedItem = colorOptions.FirstOrDefault(option =>
            string.Equals(option.Hex, color, StringComparison.OrdinalIgnoreCase))
            ?? colorOptions[0];

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    public StateEditResult? Result { get; private set; }

    private string NextAvailableName()
    {
        var name = "NewState";
        var suffix = 2;
        while (_takenNames.Contains(name))
        {
            name = $"NewState{suffix++}";
        }

        return name;
    }

    private void Header_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // DragMove can race a released button; the window simply stays put.
        }
    }

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (!NamePattern.IsMatch(name))
        {
            ShowError("State names must start with a letter or underscore and contain only letters, digits, and underscores.");
            return;
        }

        if (_takenNames.Contains(name))
        {
            ShowError($"A state named '{name}' already exists.");
            return;
        }

        var description = DescriptionBox.Text.Trim();
        Result = new StateEditResult(
            new StateEdit
            {
                Name = name,
                Description = string.IsNullOrWhiteSpace(description) ? null : description,
                EntryActions = ParseActions(EntryActionsBox.Text),
                ExitActions = ParseActions(ExitActionsBox.Text),
                Transitions = CollectConnections(),
                ReplaceTransitions = true,
                MakeInitial = InitialCheck.IsChecked == true
            },
            (ColorBox.SelectedItem as StateColorOption)?.Hex);

        DialogResult = true;
    }

    private void Cancel_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void AddConnection_Click(object sender, RoutedEventArgs e) => AddConnection(null);

    private void AddConnection(StateTransitionEdit? transition)
    {
        var row = new ConnectionRow(_connectionTargets, () =>
        {
            // removal handled per-row
        }, transition);
        _connections.Add(row);
        ConnectionsPanel.Children.Add(row.Element);

        row.RemoveRequested += (_, _) =>
        {
            _connections.Remove(row);
            ConnectionsPanel.Children.Remove(row.Element);
        };
    }

    private IReadOnlyList<StateTransitionEdit> CollectConnections() =>
        _connections
            .Select(row => row.ToEdit())
            .Where(transition => !string.IsNullOrWhiteSpace(transition.Other))
            .ToArray();

    private static IReadOnlyList<string> ParseActions(string text) =>
        text
            .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(action => action.Trim())
            .Where(action => action.Length > 0)
            .ToArray();
}

/// <summary>One editable transition row in the connections editor.</summary>
public sealed class ConnectionRow
{
    private readonly ComboBox _direction = new() { Width = 154, Height = 35, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ComboBox _other = new() { Width = 170, Height = 35, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBox _event = new() { Width = 110, Height = 35, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };
    private readonly TextBox _guard = new() { Width = 110, Height = 35, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };
    private readonly TextBox _action = new() { Width = 110, Height = 35, Padding = new Thickness(4, 2, 4, 2), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };

    public ConnectionRow(IReadOnlyList<string> targets, Action onRemove, StateTransitionEdit? initial = null)
    {
        var roundedInputStyle = Application.Current?.TryFindResource("RoundedInputTextBoxStyle") as Style;
        if (roundedInputStyle is not null)
        {
            _event.Style = roundedInputStyle;
            _guard.Style = roundedInputStyle;
            _action.Style = roundedInputStyle;
        }

        foreach (var input in new[] { _event, _guard, _action })
        {
            input.Height = 35;
            input.Padding = new Thickness(4, 2, 4, 2);
            input.VerticalContentAlignment = VerticalAlignment.Center;
        }

        _direction.Items.Add("Connects to");   // new -> other
        _direction.Items.Add("Connected from"); // other -> new
        _direction.SelectedIndex = 0;

        foreach (var target in targets)
        {
            _other.Items.Add(target);
        }

        if (_other.Items.Count > 0)
        {
            _other.SelectedIndex = 0;
        }

        if (initial is not null)
        {
            _direction.SelectedIndex = initial.Incoming ? 1 : 0;
            _other.SelectedItem = initial.Other;
            _event.Text = initial.Event ?? string.Empty;
            _guard.Text = initial.Guard ?? string.Empty;
            _action.Text = initial.Action ?? string.Empty;
        }

        _event.ToolTip = "Event — what triggers this transition (optional)";
        _guard.ToolTip = "Guard — a condition that must be true (optional)";
        _action.ToolTip = "Action — what happens during the transition (optional)";
        System.Windows.Automation.AutomationProperties.SetName(_event, "Transition event");
        System.Windows.Automation.AutomationProperties.SetName(_guard, "Transition guard");
        System.Windows.Automation.AutomationProperties.SetName(_action, "Transition action");

        var remove = new Button { Content = "Remove", Height = 35, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Top };
        remove.Click += (_, _) => { onRemove(); RemoveRequested?.Invoke(this, EventArgs.Empty); };

        // Keep direction and target together, then place optional fields on a
        // second line so none of them gets squeezed into a narrow slot.
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var endpoints = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        endpoints.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        endpoints.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_direction, 0);
        Grid.SetColumn(_other, 1);
        endpoints.Children.Add(_direction);
        endpoints.Children.Add(_other);

        var optionalFields = new WrapPanel { Orientation = Orientation.Horizontal };
        optionalFields.Children.Add(_event);
        optionalFields.Children.Add(_guard);
        optionalFields.Children.Add(_action);
        optionalFields.Children.Add(remove);

        Grid.SetRow(endpoints, 0);
        Grid.SetRow(optionalFields, 1);
        grid.Children.Add(endpoints);
        grid.Children.Add(optionalFields);

        Element = grid;
    }

    public event EventHandler? RemoveRequested;

    public FrameworkElement Element { get; }

    public StateTransitionEdit ToEdit() => new()
    {
        Other = (_other.SelectedItem as string) ?? _other.Text.Trim(),
        Event = _event.Text.Trim(),
        Guard = _guard.Text.Trim(),
        Action = _action.Text.Trim(),
        Incoming = _direction.SelectedIndex == 1
    };
}
