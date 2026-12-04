using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PlayState.App.ViewModels;

namespace PlayState.App.Views;

// `AuthView` code-behind: wires the password `PasswordBox`es (not bindable)
// to `AuthViewModel`, clears them on reset/authenticated, and submits on Enter.

public partial class AuthView : UserControl
{
    private AuthViewModel? _viewModel;

    public AuthView()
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
            _viewModel.Authenticated -= OnAuthenticated;
        }

        _viewModel = DataContext as AuthViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.Authenticated += OnAuthenticated;
        }
    }

    private void OnAuthenticated(object? sender, EventArgs e) => ClearPasswordBoxes();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_viewModel is null)
        {
            return;
        }

        // PasswordBox cannot bind; mirror VM-driven resets into the controls.
        switch (args.PropertyName)
        {
            case nameof(AuthViewModel.SignInPassword) when _viewModel.SignInPassword.Length == 0:
                SignInPasswordBox.Clear();
                break;
            case nameof(AuthViewModel.SignUpPassword) when _viewModel.SignUpPassword.Length == 0:
                SignUpPasswordBox.Clear();
                break;
            case nameof(AuthViewModel.SignUpConfirmPassword) when _viewModel.SignUpConfirmPassword.Length == 0:
                SignUpConfirmPasswordBox.Clear();
                break;
        }
    }

    private void ClearPasswordBoxes()
    {
        SignInPasswordBox.Clear();
        SignUpPasswordBox.Clear();
        SignUpConfirmPasswordBox.Clear();
    }

    private void AuthView_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _viewModel is null || _viewModel.IsBusy)
        {
            return;
        }

        if (_viewModel.SubmitCommand.CanExecute(null))
        {
            _viewModel.SubmitCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void SignUpPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel viewModel)
        {
            viewModel.SignUpPassword = ((PasswordBox)sender).Password;
        }
    }

    private void SignUpConfirmPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel viewModel)
        {
            viewModel.SignUpConfirmPassword = ((PasswordBox)sender).Password;
        }
    }

    private void SignInPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AuthViewModel viewModel)
        {
            viewModel.SignInPassword = ((PasswordBox)sender).Password;
        }
    }
}
