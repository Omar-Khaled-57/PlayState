using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PlayState.App.ViewModels;
using PlayState.Core.Security;

namespace PlayState.App.Views;

public partial class ProfileWindow : Window
{
    private readonly ProfileViewModel _viewModel;

    public ProfileWindow(LocalAuthService auth)
    {
        InitializeComponent();

        var workArea = SystemParameters.WorkArea;
        MaxWidth = Math.Max(320, workArea.Width - 32);
        MaxHeight = Math.Max(320, workArea.Height - 32);
        Width = Math.Min(Width, MaxWidth);
        Height = Math.Min(Height, MaxHeight);

        _viewModel = new ProfileViewModel(auth);
        DataContext = _viewModel;

        _viewModel.RequestClose += (_, _) => Close();
        _viewModel.SignOutRequested += (_, _) =>
        {
            SignOutRequested = true;
            Close();
        };
        _viewModel.PasswordChanged += (_, _) => ClearPasswordBoxes();
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>Set when the user chose Sign out inside the dialog.</summary>
    public bool SignOutRequested { get; private set; }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        // PasswordBox cannot bind; mirror VM-driven clears.
        switch (args.PropertyName)
        {
            case nameof(ProfileViewModel.CurrentPassword) when _viewModel.CurrentPassword.Length == 0:
                CurrentPasswordBox.Clear();
                break;
            case nameof(ProfileViewModel.NewPassword) when _viewModel.NewPassword.Length == 0:
                NewPasswordBox.Clear();
                break;
            case nameof(ProfileViewModel.ConfirmPassword) when _viewModel.ConfirmPassword.Length == 0:
                ConfirmPasswordBox.Clear();
                break;
        }
    }

    private void ClearPasswordBoxes()
    {
        CurrentPasswordBox.Clear();
        NewPasswordBox.Clear();
        ConfirmPasswordBox.Clear();
    }

    private void TopBar_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch (InvalidOperationException) { /* not a real drag */ }
        }
    }

    private void CurrentPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.CurrentPassword = ((PasswordBox)sender).Password;

    private void NewPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.NewPassword = ((PasswordBox)sender).Password;

    private void ConfirmPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.ConfirmPassword = ((PasswordBox)sender).Password;
}
