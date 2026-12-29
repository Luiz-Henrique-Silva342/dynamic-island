using System.Windows;

namespace DynamicIsland.App;

public partial class SettingsWindow : Window
{
    private readonly SettingsView _view;
    private readonly Action _resetPosition;

    public SettingsWindow(SettingsView view, Action resetPosition)
    {
        InitializeComponent();
        _resetPosition = resetPosition;
        DataContext = _view = view;
    }

    public void Refresh() => _view.Refresh();

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _view.ReloadApps();
    }

    private void OnResetPositionClicked(object sender, RoutedEventArgs e) => _resetPosition();
}
