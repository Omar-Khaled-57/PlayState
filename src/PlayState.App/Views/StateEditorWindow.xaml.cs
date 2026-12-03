using System.Text.RegularExpressions;
using System.Windows;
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

    public StateEditorWindow(
        StateDefinition? state,
        bool isInitial,
        string? color,
        IReadOnlyCollection<string> existingNames)
    {
        InitializeComponent();

        _takenNames = new HashSet<string>(existingNames, StringComparer.Ordinal);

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

    private static IReadOnlyList<string> ParseActions(string text) =>
        text
            .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(action => action.Trim())
            .Where(action => action.Length > 0)
            .ToArray();
}
