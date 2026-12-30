using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WinDns.Core;

public sealed partial class MainViewModel(INetwork network, ProviderStore store) : ObservableObject
{
    public static readonly Provider Custom = new(Guid.Empty, "Custom DNS", "", null);
    public static readonly Adapter All = new(Guid.Empty, "All active interfaces", false, null);
    private readonly DnsOperations operations = new(network);
    private Adapter[] targets = [];
    private bool updating, refreshing, initialized, discovered;
    private int revision;
    private bool preferredTouched, alternateTouched;

    [ObservableProperty] public partial IReadOnlyList<Adapter> Interfaces { get; private set; } = [];
    [ObservableProperty] public partial IReadOnlyList<Provider> Providers { get; private set; } = [];
    [ObservableProperty] public partial Adapter? SelectedInterface { get; set; }
    [ObservableProperty] public partial Provider? SelectedProvider { get; set; }
    [ObservableProperty] public partial string Preferred { get; set; } = "";
    [ObservableProperty] public partial string Alternate { get; set; } = "";
    [ObservableProperty] public partial string Current { get; private set; } = "Checking network…";
    [ObservableProperty] public partial string Details { get; private set; } = "";
    public Result? Feedback { get; private set; }
    [ObservableProperty] public partial bool Busy { get; private set; }

    public bool Ready => !Busy;
    public bool CanManage => Ready && store.Error == null;
    public bool CanEdit => CanManage && SelectedProvider != null && !Editable;
    public bool CanSave => CanManage && Editable && Valid;
    public bool Editable => SelectedProvider == Custom;
    public bool ReadOnly => !Ready || !Editable;
    public bool ShowDetails => SelectedInterface == All;
    public string PreferredError => preferredTouched && Editable ? Validation.PreferredError(Preferred) : "";
    public string AlternateError => alternateTouched && Editable ? Validation.AlternateError(Preferred, Alternate) : "";
    private bool Valid => Validation.PreferredError(Preferred) == "" && Validation.AlternateError(Preferred, Alternate) == "";
    private string Preview => new Provider(Guid.Empty, "", Preferred.Trim(),
        string.IsNullOrWhiteSpace(Alternate) ? null : Alternate.Trim()).Servers;
    public bool CanApply => Ready && NeedsApply;
    private bool NeedsApply => SelectedProvider != null && Valid &&
        targets.Any(a => a.State != new DnsState(false, Preview));
    public bool CanReset => Ready && NeedsReset;
    private bool NeedsReset => targets.Any(a => a.State?.Automatic != true);

    public void Touch(bool preferred)
    {
        if (preferred) preferredTouched = true;
        else alternateTouched = true;
        UpdateControls();
    }

    private void UpdateControls()
    {
        OnPropertyChanged(nameof(Ready));
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(Editable));
        OnPropertyChanged(nameof(ReadOnly));
        OnPropertyChanged(nameof(ShowDetails));
        OnPropertyChanged(nameof(PreferredError));
        OnPropertyChanged(nameof(AlternateError));
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(CanReset));
    }

    partial void OnBusyChanged(bool value) => UpdateControls();
    partial void OnPreferredChanged(string value) => UpdateControls();
    partial void OnAlternateChanged(string value) => UpdateControls();
    partial void OnSelectedInterfaceChanged(Adapter? value)
    {
        if (!updating) SelectCurrent();
    }

    partial void OnSelectedProviderChanged(Provider? value)
    {
        if (updating) return;
        preferredTouched = alternateTouched = false;
        Preferred = value?.Preferred ?? "";
        Alternate = value?.Alternate ?? "";
        UpdateControls();
    }

    public async Task InitializeAsync()
    {
        if (initialized) return;
        initialized = true;
        Busy = true;
        await Task.Run(store.Load);
        Providers = [.. store.Items, Custom];
        if (store.Error != null) Report(new(store.Error, true));
        Busy = false;
        await RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (refreshing || Busy) return;
        refreshing = true;
        try { await DiscoverAsync(); }
        catch (Exception ex) { Report(new(ex.Message, true)); }
        finally { refreshing = false; }
    }

    private async Task DiscoverAsync()
    {
        var currentRevision = revision;
        IReadOnlyList<Adapter> found;
        try { found = await Task.Run(network.Discover); }
        catch
        {
            if (currentRevision != revision) return;
            Interfaces = [];
            SelectedInterface = null;
            SelectCurrent();
            throw;
        }
        if (currentRevision != revision) return;
        if (discovered && Interfaces.Where(a => a != All).SequenceEqual(found)) return;
        var oldTargets = discovered ? targets : null;
        discovered = true;
        var previous = SelectedInterface?.Id;
        updating = true;
        Interfaces = found.Count == 0 ? [] : [.. found, All];
        SelectedInterface = Interfaces.FirstOrDefault(a => a.Id == previous)
            ?? found.FirstOrDefault(a => a.IsDefault) ?? found.FirstOrDefault();
        updating = false;
        SelectCurrent(oldTargets);
    }

    private Provider? Match(DnsState state) => store.Items.FirstOrDefault(p => p.Servers == state.Servers);

    private string Describe(Adapter adapter)
    {
        if (adapter.State is not { } state) return adapter.Error ?? "Unavailable";
        var mode = state.Automatic ? "Automatic (DHCP)" : "Manual";
        var provider = Match(state);
        var addresses = state.Servers == "" ? "No IPv4 servers" : state.Servers;
        return mode + (provider == null ? "" : " · " + provider.Name) + "\n" + addresses;
    }

    private void SelectCurrent(Adapter[]? previous = null)
    {
        targets = SelectedInterface == All ? Interfaces.Where(a => a != All).ToArray()
            : SelectedInterface is { } selected ? [selected] : [];
        var first = targets.FirstOrDefault();
        var identical = first?.State != null && targets.All(a => a.State == first.State);
        Details = ShowDetails ? string.Join("\n\n", targets.Select(a => a + "\n" + Describe(a))) : "";
        Current = first == null ? "No active IPv4 interfaces" : !ShowDetails ? Describe(first)
            : identical ? $"{targets.Length} interfaces · {Describe(first)}"
            : $"{targets.Length} interfaces · Mixed configurations";

        if (previous != null && previous.Select(a => (a.Id, a.State)).SequenceEqual(targets.Select(a => (a.Id, a.State))))
        {
            UpdateControls();
            return;
        }
        var manual = identical && first?.State is { Automatic: false } ? first.State : null;
        SelectedProvider = manual == null ? null : Match(manual) ?? Custom;
        var addresses = manual?.Servers.Split(", ") ?? [];
        Preferred = addresses.ElementAtOrDefault(0) ?? "";
        Alternate = addresses.ElementAtOrDefault(1) ?? "";
        preferredTouched = alternateTouched = false;
        UpdateControls();
    }

    public Task ModifyProvidersAsync(Action<ProviderStore> modify, Guid? selection = null) => RunAsync(async () =>
    {
        await Task.Run(() => modify(store));
        updating = true;
        Providers = [.. store.Items, Custom];
        updating = false;
        SelectCurrent();
        if (selection != null) SelectedProvider = Providers.First(p => p.Id == selection);
        Report(new("Providers updated.", false));
    });

    public Task ChangeAsync(bool reset, Func<string, Task<bool>> confirm) => RunAsync(async () =>
    {
        if (reset ? !NeedsReset : !NeedsApply) return;
        var servers = reset ? null : Preview;
        var snapshot = targets;
        if (ShowDetails && !await confirm(string.Join("\n", snapshot.Select(a => a.Name)))) return;
        Report(await operations.ChangeAsync(snapshot, servers));
        await DiscoverAsync();
        SelectCurrent();
    });

    [RelayCommand]
    public Task FlushAsync() => RunAsync(async () => Report(await operations.FlushAsync()));

    private void Report(Result result)
    {
        Feedback = result;
        OnPropertyChanged(nameof(Feedback));
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (Busy) return;
        revision++;
        Busy = true;
        try { await action(); }
        catch (Exception ex) { Report(new(ex.Message, true)); }
        finally { Busy = false; }
    }
}
