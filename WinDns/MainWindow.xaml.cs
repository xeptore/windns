using System.Net.NetworkInformation;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WinDns.Core;

namespace WinDns;

public partial class MainWindow : Window
{
    private readonly ProviderStore store = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinDns", "providers.json"));
    private MainViewModel Model { get; }
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer timer;
    private bool dialogOpen;

    public MainWindow()
    {
        Model = new(new WindowsNetwork(), store);
        InitializeComponent();
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(5);
        timer.Tick += async (_, _) => await Refresh();
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);
        Root.Loaded += async (_, _) =>
        {
            var dpi = Root.XamlRoot.RasterizationScale;
            AppWindow.ResizeClient(new((int)(480 * dpi), Math.Min((int)(660 * dpi), area.WorkArea.Height - 64)));
            await Model.InitializeAsync();
            timer.Start();
        };
        Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Model.Feedback) || Model.Feedback is not { } result) return;
            Message.Text = result.Message;
            Status.Severity = result.Failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;
            Status.IsOpen = true;
        };
        NetworkChange.NetworkAddressChanged += NetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += NetworkChanged;
        Closed += (_, _) =>
        {
            timer.Stop();
            NetworkChange.NetworkAddressChanged -= NetworkChanged;
            NetworkChange.NetworkAvailabilityChanged -= NetworkChanged;
        };
    }

    private void NetworkChanged(object? sender, EventArgs args) =>
        DispatcherQueue.TryEnqueue(async () => await Refresh());

    private Task Refresh() => dialogOpen ? Task.CompletedTask : Model.RefreshAsync();

    private void InterfaceChanged(object sender, SelectionChangedEventArgs args)
    {
        if (((ComboBox)sender).SelectedItem is Adapter adapter) Model.SelectedInterface = adapter;
    }

    private void ProviderChanged(object sender, SelectionChangedEventArgs args)
    {
        if (((ComboBox)sender).SelectedItem is Provider provider) Model.SelectedProvider = provider;
    }

    private void AddressLostFocus(object sender, RoutedEventArgs args) => Model.Touch(ReferenceEquals(sender, Preferred));
    private async void Apply(object sender, RoutedEventArgs args) => await Change(false);
    private async void Reset(object sender, RoutedEventArgs args) => await Change(true);

    private Task Change(bool reset) => Model.ChangeAsync(reset, names => Confirm(
        reset ? "Reset DNS on all interfaces?" : "Apply DNS to all interfaces?",
        "This will change IPv4 DNS on these interfaces. Changing VPN DNS can disrupt private network access.\n\n" + names,
        reset ? "Reset" : "Apply"));

    private async Task<bool> Confirm(string title, string message, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = title,
            Content = new ScrollViewer
            {
                MaxHeight = 320,
                Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }
            },
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        return await Show(dialog);
    }

    private async Task<bool> Show(ContentDialog dialog)
    {
        dialogOpen = true;
        try { return await dialog.ShowAsync() == ContentDialogResult.Primary; }
        finally { dialogOpen = false; }
    }

    private async void Add(object sender, RoutedEventArgs args) => await EditProvider(null);
    private async void Edit(object sender, RoutedEventArgs args) => await EditProvider(Model.SelectedProvider);
    private async void SaveAs(object sender, RoutedEventArgs args) =>
        await EditProvider(new(Guid.Empty, "", Model.Preferred, Model.Alternate));

    private async Task EditProvider(Provider? provider)
    {
        var editor = new ProviderDialog(store.Items, provider) { XamlRoot = Root.XamlRoot };
        if (await Show(editor))
        {
            var saved = editor.Value;
            await Model.ModifyProvidersAsync(s => s.Save(saved), saved.Id);
        }
    }

    private async void Delete(object sender, RoutedEventArgs args)
    {
        var provider = Model.SelectedProvider!;
        if (await Confirm("Delete provider?", provider.Name, "Delete"))
            await Model.ModifyProvidersAsync(s => s.Delete(provider.Id));
    }

    private async void Restore(object sender, RoutedEventArgs args)
    {
        if (await Confirm("Restore missing defaults?", "Add missing predefined providers to your list.", "Restore"))
            await Model.ModifyProvidersAsync(s => s.Restore());
    }
}
