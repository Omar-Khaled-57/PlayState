using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PlayState.App.ViewModels;

namespace PlayState.App.Views;

/// <summary>
/// Legacy standalone account-creation view (registered `DataTemplate`, not
/// shown by the shell which uses unified `AuthView`). Kept compiled for
/// compatibility. Wires both `PasswordBox`es to the view model and clears
/// them when it empties them.
/// </summary>
public partial class CreateAccountView : UserControl
{
    private CreateAccountViewModel? _viewModel;

    public CreateAccountView()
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

        _viewModel = DataContext as CreateAccountViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_viewModel is null)
        {
            return;
        }

        if (args.PropertyName == nameof(CreateAccountViewModel.Password) && _viewModel.Password.Length == 0)
        {
            PasswordBox.Clear();
        }

        if (args.PropertyName == nameof(CreateAccountViewModel.ConfirmPassword) && _viewModel.ConfirmPassword.Length == 0)
        {
            ConfirmBox.Clear();
        }
    }

    private void PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is CreateAccountViewModel viewModel)
        {
            viewModel.Password = ((PasswordBox)sender).Password;
        }
    }

    private void ConfirmBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is CreateAccountViewModel viewModel)
        {
            viewModel.ConfirmPassword = ((PasswordBox)sender).Password;
        }
    }
}
