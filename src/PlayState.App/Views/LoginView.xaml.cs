using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PlayState.App.ViewModels;

namespace PlayState.App.Views;

/// <summary>
/// Legacy standalone sign-in view (registered `DataTemplate`, not shown by the
/// shell which uses unified `AuthView`). Kept compiled for compatibility.
/// Wires the `PasswordBox` (not bindable) to `LoginViewModel.Password` and
/// clears it when the view model empties it.
/// </summary>
public partial class LoginView : UserControl
{
    private LoginViewModel? _viewModel;

    public LoginView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HookViewModel();
    }

    private void HookViewModel()
    {
        if (ReferenceEquals(DataContext, _viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as LoginViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(LoginViewModel.Password) && _viewModel?.Password.Length == 0)
        {
            PasswordBox.Clear();
        }
    }

    private void PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = ((PasswordBox)sender).Password;
        }
    }
}
