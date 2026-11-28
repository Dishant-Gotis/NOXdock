using Avalonia.Controls;
using NOXdock.App.ViewModels;

namespace NOXdock.App.Views;

/// <summary>
/// Dedicated dark-themed Settings window for configuring NOXdock bridges, island behaviour, and preferences.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    public SettingsWindow()
        : this(new SettingsViewModel())
    {
    }

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
