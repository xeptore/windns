namespace WinDns.Core;

public sealed record DnsState(bool Automatic, string Servers);
public sealed record Adapter(Guid Id, string Name, bool IsDefault, DnsState? State, string? Error = null)
{
    public override string ToString() => IsDefault ? Name + " (Default)" : Name;
}

public interface INetwork
{
    IReadOnlyList<Adapter> Discover();
    DnsState Read(Guid id);
    void Set(Guid id, string? servers);
    void Flush();
}

public sealed record Result(string Message, bool Failed);

public sealed class DnsOperations(INetwork network)
{
    public async Task<Result> ChangeAsync(IReadOnlyList<Adapter> targets, string? servers)
    {
        var lines = new List<string>();
        var failed = false;
        var changed = false;
        foreach (var target in targets)
        {
            try
            {
                await Task.Run(() => network.Set(target.Id, servers));
                changed = true;
                for (var attempt = 0; ; attempt++)
                {
                    var current = await Task.Run(() => network.Read(target.Id));
                    if (servers == null ? current.Automatic : !current.Automatic && current.Servers == servers)
                        break;
                    if (attempt == 9) throw new IOException("DNS verification failed.");
                    await Task.Delay(250);
                }
                lines.Add(target.Name + " — DNS verified");
            }
            catch (Exception ex)
            {
                failed = true;
                lines.Add(target.Name + " — " + ex.Message);
            }
        }
        if (changed)
        {
            var cache = await FlushAsync();
            failed |= cache.Failed;
            lines.Add(cache.Message);
        }
        return new(string.Join(Environment.NewLine, lines), failed);
    }

    public async Task<Result> FlushAsync()
    {
        try
        {
            await Task.Run(network.Flush);
            return new("DNS cache flushed.", false);
        }
        catch (Exception ex)
        {
            return new("Cache flush failed — " + ex.Message, true);
        }
    }
}
