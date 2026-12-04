using System.Windows;
using System.Windows.Input;

namespace PlayState.App.Views;

/// <summary>
/// Modal dialog to name a saved event cycle. Shows a preview of the event
/// sequence; validates non-empty, no colon, and unique (case-insensitive,
/// ignoring the `name: ` prefix). Returns the trimmed name via `Result`.
/// </summary>
public partial class EventCycleNameWindow : Window
{
    private readonly HashSet<string> _existingNames;

    public EventCycleNameWindow(string eventSequence, IEnumerable<string> existingLabels)
    {
        InitializeComponent();

        CyclePreview.Text = eventSequence;
        _existingNames = existingLabels
            .Select(ExtractName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    public string? Result { get; private set; }

    private void Header_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // Ignore a mouse release that races the drag request.
            }
        }
    }

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            ShowError("Enter a name for this cycle.");
            return;
        }

        if (name.Contains(':'))
        {
            ShowError("Cycle names cannot contain a colon.");
            return;
        }

        if (_existingNames.Contains(name))
        {
            ShowError($"A cycle named '{name}' already exists.");
            return;
        }

        Result = name;
        DialogResult = true;
    }

    private void Cancel_OnClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private static string ExtractName(string label)
    {
        var separatorIndex = label.IndexOf(": ", StringComparison.Ordinal);
        return separatorIndex > 0 ? label[..separatorIndex] : label;
    }
}
