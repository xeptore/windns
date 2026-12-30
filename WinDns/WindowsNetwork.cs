using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using WinDns.Core;

namespace WinDns;

internal sealed class WindowsNetwork : INetwork
{
    private static IEnumerable<NetworkInterface> Active() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n =>
            n.OperationalStatus == OperationalStatus.Up &&
            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
            n.Supports(NetworkInterfaceComponent.IPv4));

    public IReadOnlyList<Adapter> Discover()
    {
        var route = new uint[14]; // MIB_IPFORWARDROW, including five metric fields
        var defaultIndex = GetBestRoute(0, 0, route) == 0 && route[0] == 0 && route[1] == 0
            ? (int?)route[4] : null;
        return Active().Select(n =>
        {
            var id = Guid.Parse(n.Id);
            var isDefault = false;
            try
            {
                var properties = n.GetIPProperties();
                isDefault = properties.GetIPv4Properties()?.Index == defaultIndex && defaultIndex != null;
                return new Adapter(id, n.Name, isDefault, ReadSettings(id, properties));
            }
            catch (Exception ex) when (ex is NetworkInformationException or Win32Exception)
            {
                return new Adapter(id, n.Name, isDefault, null, ex.Message);
            }
        }).OrderBy(n => n.Name).ToArray();
    }

    private static NetworkInterface Find(Guid id) =>
        Active().FirstOrDefault(n => Guid.Parse(n.Id) == id)
        ?? throw new IOException("Interface disconnected.");

    public DnsState Read(Guid id) => ReadSettings(id, Find(id).GetIPProperties());

    private static DnsState ReadSettings(Guid id, IPInterfaceProperties properties)
    {
        var settings = new Settings { Version = 1 };
        Check(GetInterfaceDnsSettings(id, ref settings));
        try
        {
            var automatic = string.IsNullOrWhiteSpace(Marshal.PtrToStringUni(settings.NameServer));
            var servers = properties.DnsAddresses.Where(ip => ip.AddressFamily == AddressFamily.InterNetwork);
            return new(automatic, string.Join(", ", servers));
        }
        finally
        {
            FreeInterfaceDnsSettings(ref settings);
        }
    }

    public void Set(Guid id, string? servers)
    {
        var adapter = Find(id);
        if (servers == null)
        {
            var index = adapter.GetIPProperties().GetIPv4Properties().Index;
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { "interface", "ipv4", "set", "dnsservers", $"name={index}", "source=dhcp" }
            };
            using var process = Process.Start(start) ?? throw new IOException("Could not start netsh.");
            if (!process.WaitForExit(15000))
            {
                process.Kill();
                throw new IOException("DHCP reset timed out.");
            }
            if (process.ExitCode != 0) throw new IOException($"DHCP reset failed (netsh exit {process.ExitCode}).");
            return;
        }

        // DNS_SETTING_NAMESERVER alone selects static IPv4 servers.
        var settings = new Settings { Version = 1, Flags = 2, NameServer = Marshal.StringToHGlobalUni(servers) };
        try
        {
            Check(SetInterfaceDnsSettings(id, ref settings));
        }
        finally
        {
            Marshal.FreeHGlobal(settings.NameServer);
        }
    }

    public void Flush()
    {
        if (!DnsFlushResolverCache()) throw new Win32Exception();
    }

    private static void Check(uint status)
    {
        if (status != 0) throw new Win32Exception((int)status);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Settings
    {
        public uint Version;
        public ulong Flags;
        public IntPtr Domain, NameServer, SearchList;
        public uint RegistrationEnabled, RegisterAdapterName, EnableLlmnr, QueryAdapterName;
        public IntPtr ProfileNameServer;
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetBestRoute(uint destination, uint source, [Out] uint[] route);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetInterfaceDnsSettings(Guid id, ref Settings settings);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint SetInterfaceDnsSettings(Guid id, ref Settings settings);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern void FreeInterfaceDnsSettings(ref Settings settings);

    [DllImport("dnsapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool DnsFlushResolverCache();
}
