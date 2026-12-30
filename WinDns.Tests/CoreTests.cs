using WinDns.Core;
using Xunit;

namespace WinDns.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "providers.json");
    private readonly FakeNetwork network = new();
    private ProviderStore Store()
    {
        var store = new ProviderStore(path);
        store.Load();
        return store;
    }

    public void Dispose()
    {
        if (File.Exists(path)) Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Theory]
    [InlineData(" 0.1.2.255 ", true)]
    [InlineData("1.2.3.4", true)]
    [InlineData("", false)]
    [InlineData("1.2.3", false)]
    [InlineData("1.2.3.4.5", false)]
    [InlineData("1.2.3.256", false)]
    [InlineData("1.2.3.04", false)]
    [InlineData("1.2.3.+4", false)]
    [InlineData("1.2.3. 4", false)]
    [InlineData("1.2..4", false)]
    [InlineData("1.2.3.٤", false)]
    [InlineData("::1", false)]
    public void IPv4(string value, bool expected) => Assert.Equal(expected, Validation.IsIPv4(value));

    [Fact]
    public void ProvidersPersistAndRestoreWithoutReplacingEdits()
    {
        var store = Store();
        Assert.Equal(new[] { "AdGuard", "Cloudflare", "Google", "OpenDNS", "Quad9" }, store.Items.Select(p => p.Name));
        var custom = new Provider(Guid.NewGuid(), "Local", "10.0.0.1", null);
        store.Save(custom);
        var edited = store.Items.First() with { Name = "Renamed" };
        store.Save(edited);
        store.Delete(store.Items.Single(p => p.Name == "Google").Id);
        Assert.DoesNotContain(Store().Items, p => p.Name == "Google");
        store.Restore();
        store.Restore();
        Assert.Equal(6, Store().Items.Count);
        Assert.Contains(edited, Store().Items);
        Assert.Contains(custom, Store().Items);
    }

    [Fact]
    public void StaleProviderStoreCannotOverwriteAnotherEdit()
    {
        var first = Store();
        var stale = Store();
        first.Delete(first.Items[0].Id);
        Assert.Throws<IOException>(stale.Restore);
        Assert.Equal(4, Store().Items.Count);
    }

    [Fact]
    public void RejectDuplicatesAndPreserveFile()
    {
        var store = Store();
        var original = File.ReadAllText(path);
        var entry = new Provider(Guid.NewGuid(), " google ", "1.2.3.4", null);
        Assert.Throws<InvalidDataException>(() => store.Save(entry));
        Assert.Throws<InvalidDataException>(() => store.Save(entry with { Name = "Local", Alternate = " 1.2.3.4 " }));
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("[{}]")]
    public void CorruptFileIsReadOnly(string content)
    {
        Store();
        File.WriteAllText(path, content);
        var store = Store();
        Assert.NotNull(store.Error);
        Assert.Throws<InvalidOperationException>(store.Restore);
        Assert.Equal(content, File.ReadAllText(path));
    }

    private async Task<MainViewModel> Start()
    {
        var vm = new MainViewModel(network, new ProviderStore(path));
        await vm.InitializeAsync();
        return vm;
    }

    [Fact]
    public async Task MissingDefaultFallsBackAndEmptyNetworkIsReported()
    {
        network.Adapters[1] = network.Adapters[1] with { IsDefault = false };
        var vm = await Start();
        Assert.Equal("Wi-Fi", vm.SelectedInterface!.Name);
        network.Adapters.Clear();
        var offline = await Start();
        Assert.Empty(offline.Interfaces);
        Assert.Contains("No active", offline.Current);
        Assert.False(offline.CanReset);
    }

    [Fact]
    public async Task DefaultSelectionAndDisconnect()
    {
        var vm = await Start();
        Assert.Equal("VPN", vm.SelectedInterface!.Name);
        vm.SelectedInterface = vm.Interfaces[0];
        network.Adapters[0] = network.Adapters[0] with { Name = "Renamed" };
        await vm.RefreshAsync();
        Assert.Equal("Renamed", vm.SelectedInterface!.Name);
        network.Adapters.RemoveAt(0);
        await vm.RefreshAsync();
        Assert.Equal("VPN", vm.SelectedInterface!.Name);
        network.Adapters.Clear();
        await vm.RefreshAsync();
        Assert.Null(vm.SelectedInterface);
        Assert.False(vm.CanApply);
    }

    [Theory]
    [InlineData("8.8.8.8, 8.8.4.4", "Google")]
    [InlineData("8.8.4.4, 8.8.8.8", "Custom DNS")]
    [InlineData("8.8.8.8", "Custom DNS")]
    [InlineData("8.8.8.8, 8.8.4.4, 1.1.1.1", "Custom DNS")]
    public async Task MatchWholeOrderedList(string servers, string name)
    {
        network.Adapters[1] = network.Adapters[1] with { State = new(false, servers) };
        var vm = await Start();
        Assert.Equal(name, vm.SelectedProvider!.Name);
        Assert.Equal(servers.Split(", ")[0], vm.Preferred);
        Assert.Equal(servers.Split(", ").Length > 2, vm.CanApply);
    }

    [Fact]
    public async Task AutomaticAndMixedAreUnselected()
    {
        var vm = await Start();
        Assert.Null(vm.SelectedProvider);
        Assert.Contains("Google", vm.Current);
        vm.SelectedInterface = MainViewModel.All;
        Assert.Contains("Mixed", vm.Current);
        Assert.Null(vm.SelectedProvider);
        network.Adapters[0] = network.Adapters[0] with { State = network.Adapters[1].State };
        await vm.RefreshAsync();
        Assert.Equal(MainViewModel.All, vm.SelectedInterface);
        Assert.Contains("Automatic", vm.Current);
        Assert.False(vm.CanReset);
    }

    [Fact]
    public async Task PreviewAndProviderChangesNeverWriteDns()
    {
        var vm = await Start();
        vm.SelectedProvider = MainViewModel.Custom;
        vm.Preferred = "1.2.";
        Assert.False(vm.CanApply);
        Assert.Empty(vm.PreferredError);
        vm.Touch(true);
        Assert.NotEmpty(vm.PreferredError);
        vm.Preferred = " 1.2.3.4 ";
        vm.Alternate = "1.2.3.4";
        Assert.False(vm.CanSave);
        vm.Alternate = "";
        Assert.True(vm.CanApply);
        await vm.RefreshAsync();
        Assert.True(vm.CanSave);
        await vm.ModifyProvidersAsync(s => s.Delete(s.Items[0].Id));
        Assert.Empty(network.Writes);
    }

    [Fact]
    public async Task ConfirmationBlocksConflictingOperationsAndCancellationWritesNothing()
    {
        var vm = await Start();
        vm.SelectedInterface = MainViewModel.All;
        vm.SelectedProvider = vm.Providers[0];
        var gate = new TaskCompletionSource<bool>();
        var pending = vm.ChangeAsync(false, names =>
        {
            Assert.Contains("VPN", names);
            Assert.Contains("Wi-Fi", names);
            return gate.Task;
        });
        Assert.True(vm.Busy);
        Assert.False(vm.CanApply);
        Assert.False(vm.CanReset);
        await vm.FlushAsync();
        gate.SetResult(false);
        await pending;
        Assert.True(vm.Ready);
        Assert.Empty(network.Writes);
        Assert.Equal(0, network.Flushes);
    }

    [Fact]
    public async Task PartialFailureKeepsSuccessAndReportsCacheFailure()
    {
        var vm = await Start();
        vm.SelectedInterface = MainViewModel.All;
        vm.SelectedProvider = vm.Providers[0];
        network.Fail = network.Adapters[0].Id;
        network.FailFlush = true;
        await vm.ChangeAsync(false, _ => Task.FromResult(true));
        Assert.True(vm.Feedback!.Failed);
        Assert.Contains("Wi-Fi — Denied", vm.Feedback.Message);
        Assert.Contains("VPN — DNS verified", vm.Feedback.Message);
        Assert.Contains("Cache flush failed", vm.Feedback.Message);
        Assert.Equal(1, network.Flushes);
        Assert.Single(network.Writes);
        Assert.False(network.Adapters[1].State!.Automatic);
        Assert.True(vm.Ready);
    }

    [Fact]
    public async Task UnrelatedChangesPreserveDraftAndExternalDnsChangesRefreshSelection()
    {
        var vm = await Start();
        vm.SelectedProvider = MainViewModel.Custom;
        vm.Preferred = "10.0.";
        network.Adapters[0] = network.Adapters[0] with { IsDefault = true };
        await vm.RefreshAsync();
        Assert.Equal("10.0.", vm.Preferred);
        network.Adapters[1] = network.Adapters[1] with { State = new(false, "1.1.1.1, 1.0.0.1") };
        await vm.RefreshAsync();
        Assert.Equal("Cloudflare", vm.SelectedProvider!.Name);
        Assert.False(vm.CanApply);
    }

    [Fact]
    public async Task FailedVerificationIsReportedAndCacheFlushed()
    {
        var vm = await Start();
        network.IgnoreWrite = true;
        vm.SelectedProvider = vm.Providers[0];
        await vm.ChangeAsync(false, _ => throw new Exception());
        Assert.True(vm.Feedback!.Failed);
        Assert.Contains("verification failed", vm.Feedback.Message);
        Assert.Equal(1, network.Flushes);
        Assert.True(vm.Ready);
    }

    [Fact]
    public async Task ApplyAndResetVerifyAndRefresh()
    {
        var vm = await Start();
        vm.SelectedProvider = MainViewModel.Custom;
        vm.Preferred = " 10.1.0.1 ";
        await vm.ChangeAsync(false, _ => throw new Exception());
        Assert.False(vm.CanApply);
        Assert.Contains("10.1.0.1", vm.Current);
        await vm.ChangeAsync(true, _ => throw new Exception());
        Assert.False(vm.CanReset);
        Assert.Null(vm.SelectedProvider);
        Assert.Equal(2, network.Flushes);
    }

    private sealed class FakeNetwork : INetwork
    {
        public List<Adapter> Adapters { get; } =
        [
            new(Guid.NewGuid(), "Wi-Fi", false, new(false, "1.1.1.1")),
            new(Guid.NewGuid(), "VPN", true, new(true, "8.8.8.8, 8.8.4.4"))
        ];
        public Guid Fail { get; set; }
        public bool FailFlush { get; set; }
        public bool IgnoreWrite { get; set; }
        public int Flushes { get; private set; }
        public List<Guid> Writes { get; } = [];
        public IReadOnlyList<Adapter> Discover() => Adapters.ToArray();
        public DnsState Read(Guid id) => Adapters.Single(a => a.Id == id).State!;
        public void Set(Guid id, string? servers)
        {
            if (id == Fail) throw new IOException("Denied");
            Writes.Add(id);
            if (IgnoreWrite) return;
            var index = Adapters.FindIndex(a => a.Id == id);
            Adapters[index] = Adapters[index] with { State = new(servers == null, servers ?? "10.0.0.1") };
        }

        public void Flush()
        {
            Flushes++;
            if (FailFlush) throw new IOException("Denied");
        }
    }
}
