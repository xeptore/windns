using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinDns.Core;

public sealed record Provider(Guid Id, string Name, string Preferred, string? Alternate)
{
    [JsonIgnore]
    public string Servers => Alternate == null ? Preferred : Preferred + ", " + Alternate;
    public override string ToString() => Name;
}

public static class Validation
{
    public static bool IsIPv4(string address)
    {
        var parts = address.Trim().Split('.');
        return parts.Length == 4 && parts.All(part =>
            part.Length is >= 1 and <= 3 && (part.Length == 1 || part[0] != '0') &&
            part.All(char.IsAsciiDigit) && byte.TryParse(part, out _));
    }

    public static string PreferredError(string value) =>
        IsIPv4(value) ? "" : "Enter an IPv4 address.";

    public static string AlternateError(string preferred, string alternate)
    {
        if (string.IsNullOrWhiteSpace(alternate)) return "";
        if (!IsIPv4(alternate)) return "Enter an IPv4 address.";
        return preferred.Trim() == alternate.Trim() ? "Use a different address." : "";
    }

    public static string NameError(string name, Guid id, IEnumerable<Provider> providers)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Enter a provider name.";
        if (name.Trim().Length > 60 || name.Any(char.IsControl)) return "Use up to 60 printable characters.";
        if (name.Trim().Equals("Custom DNS", StringComparison.OrdinalIgnoreCase) ||
            providers.Any(p => p.Id != id && p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
            return "Choose a different name.";
        return "";
    }
}

public sealed class ProviderStore(string path)
{
    private static readonly Provider[] Defaults =
    [
        new(new("e893c203-a880-4714-a499-67c410088067"), "Cloudflare", "1.1.1.1", "1.0.0.1"),
        new(new("66ec2a38-8e40-4b1f-bba6-535be049afbf"), "Google", "8.8.8.8", "8.8.4.4"),
        new(new("ea76ea39-2426-4b01-a9f0-04e129d3969f"), "Quad9", "9.9.9.9", "149.112.112.112"),
        new(new("3dad924c-c742-4512-9362-148fe7c05433"), "OpenDNS", "208.67.222.222", "208.67.220.220"),
        new(new("62bf14ac-50ae-4349-8169-de2a9d8bd525"), "AdGuard", "94.140.14.14", "94.140.15.15")
    ];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private string? loadedJson;
    public IReadOnlyList<Provider> Items { get; private set; } = [];
    public string? Error { get; private set; }

    public void Load()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!File.Exists(path))
            {
                Commit(Defaults);
                return;
            }

            loadedJson = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<Provider[]>(loadedJson)
                ?? throw new InvalidDataException();
            Items = Check(loaded);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Items = Check(Defaults);
            Error = "Cannot read providers.json. Using defaults temporarily. Check the file and restart.";
        }
    }

    public void Save(Provider provider) => Commit(Items.Where(p => p.Id != provider.Id).Append(provider));
    public void Delete(Guid id) => Commit(Items.Where(p => p.Id != id));

    public void Restore()
    {
        var missing = Defaults.Where(d => Items.All(p => p.Id != d.Id &&
            !p.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase)));
        Commit(Items.Concat(missing));
    }

    private static Provider[] Check(IEnumerable<Provider> providers)
    {
        var result = new List<Provider>();
        foreach (var p in providers)
        {
            if (p?.Name is null || p.Preferred is null || p.Id == Guid.Empty ||
                result.Any(item => item.Id == p.Id) ||
                Validation.NameError(p.Name, p.Id, result) != "" ||
                Validation.PreferredError(p.Preferred) != "" ||
                Validation.AlternateError(p.Preferred, p.Alternate ?? "") != "")
                throw new InvalidDataException("Invalid or duplicate provider.");

            result.Add(p with
            {
                Name = p.Name.Trim(),
                Preferred = p.Preferred.Trim(),
                Alternate = string.IsNullOrWhiteSpace(p.Alternate) ? null : p.Alternate.Trim()
            });
        }
        return result.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private void Commit(IEnumerable<Provider> providers)
    {
        if (Error != null) throw new InvalidOperationException(Error);
        var next = Check(providers);
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        if ((File.Exists(path) ? File.ReadAllText(path) : null) != loadedJson)
            throw new IOException("providers.json changed elsewhere. Restart WinDns before editing.");

        var json = JsonSerializer.Serialize(next, Options);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
            loadedJson = json;
            Items = next;
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
