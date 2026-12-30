# WinDns

WinDns is a compact Windows 11 x64 utility for viewing and changing IPv4 DNS on individual network interfaces or all active interfaces. It uses WinUI 3, the Windows App SDK, .NET 10 and CommunityToolkit.Mvvm.

## Install

Download `WinDns-win-x64.zip` and its `.sha256` file from the [latest release](https://github.com/xeptore/windns/releases/latest). For a build from Actions, download the **WinDns-win-x64** artifact and extract it first.

Compare the hash from PowerShell with the first value in the checksum file.

```powershell
Get-FileHash .\WinDns-win-x64.zip -Algorithm SHA256
Get-Content .\WinDns-win-x64.zip.sha256
```

Extract the ZIP to a trusted local folder, keep all files together and run `WinDns.exe`. Approve the administrator prompt to use the app. The unpackaged build includes the .NET and Windows App SDK runtimes. The release workflow produces unsigned binaries.

## Use

1. Choose an active interface. WinDns marks the Windows IPv4 default route and selects it on startup. If no default exists, it selects the first available interface. Refresh manually or let network notifications and a five-second check update the list.
2. Check **Current DNS** for the effective IPv4 servers, mode and any matching provider. **All active interfaces** shows a summary and expandable details.
3. Preview a provider or choose **Custom DNS**. Enter a preferred IPv4 address and optionally a different alternate. A manual configuration with more than two servers displays its full list in Current DNS. Applying a two-field preview replaces that list.
4. Choose **Apply DNS** to set manual DNS or **Reset to DHCP** to obtain DNS automatically. For all interfaces, check the list and VPN warning before confirming. WinDns verifies each interface and keeps successful changes if others fail.
5. WinDns flushes the system resolver cache after successful writes. **Flush Cache** runs independently. Check the feedback for separate configuration and cache results.

The provider buttons add, edit, delete and restore missing defaults. **Save as provider** stores custom addresses. Provider edits and previews leave Windows DNS untouched.

Providers live in `%LocalAppData%\WinDns\providers.json` for the account running the elevated app. The first launch seeds AdGuard, Cloudflare, Google, OpenDNS and Quad9. Restore skips existing IDs and names. If the file is invalid, WinDns uses temporary defaults and disables editing. Back up the file, correct it or move it aside, then restart. Moving it aside seeds a fresh list.

## Development

- `WinDns.Core` contains the view model, validation, provider persistence and DNS operation coordination.
- `WinDns` contains the WinUI views and Windows adapter. It reads effective addresses through .NET network interfaces, checks the IPv4 route through GetBestRoute and reads static settings through GetInterfaceDnsSettings. Manual writes use SetInterfaceDnsSettings with only DNS_SETTING_NAMESERVER. Reset uses system netsh with a numeric interface index and fixed IPv4 arguments. Cache flushing uses DnsFlushResolverCache.
- `WinDns.Tests` uses temporary files and an in-memory implementation of INetwork.

On macOS, use the .NET 10 SDK or a newer SDK compatible with the target. Run the portable tests from the repository root.

```sh
dotnet test WinDns.Tests -c Release
```

With only .NET 11 installed, use `DOTNET_ROLL_FORWARD=Major dotnet test WinDns.Tests -c Release`. This tests the net10.0 build on the newer runtime. The Windows XAML compiler requires Windows.

The [Windows x64 workflow](.github/workflows/windows.yml) pins SDK 10.0.405 through global.json. Branch pushes, pull requests, manual runs and version tags build, test and upload a ZIP and checksum. Download the artifact to a Windows 11 x64 machine and follow the [acceptance checklist](WINDOWS-TESTING.md).

On a Windows development machine with WinApp CLI, inspect the restored project and run the unpackaged app using these commands.

```powershell
dotnet restore WinDns.slnx
winapp find-api members OverlappedPresenter --filter IsResizable --json --project-dir WinDns
winapp run WinDns/WinDns.csproj --detach --json
```

## Releases

Before the first release, a repository administrator must enable **Settings → Releases → Enable release immutability**. GitHub applies this setting to future releases only. The publishing job uses the `release` environment.

1. Keep user-facing changes under `## Unreleased` in the [changelog](CHANGELOG.md). For a release, insert a heading such as `## v0.1.0` directly below it and move the notes under that heading. Leave `## Unreleased` ready for the next change.
2. Commit the changelog and tag that commit with the exact heading version. Only a pushed `vMAJOR.MINOR.PATCH` tag publishes. The build takes its .NET version from the tag.
3. The release job requires exactly one nonempty matching section, checks the ZIP against its SHA-256 digest and publishes both files as the latest release. The notes link to the tagged changelog section. The job checks GitHub's immutable flag after publishing and reports an error if it is false.

[WinUI 3](https://learn.microsoft.com/en-us/windows/apps/winui/winui3/) · [WinUI agent plugin](https://learn.microsoft.com/en-us/windows/apps/develop/ai-assisted/winui-agent-plugin) · [Self-contained deployment](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/self-contained-deploy/deploy-self-contained-apps)
