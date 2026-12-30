# Windows 11 acceptance checklist

Use a disposable Windows 11 x64 test machine with a DHCP-enabled adapter, working IPv6 and a test VPN. Use a second adapter for batch checks. Record the original DNS values and modes, including any manual settings, before proceeding. Use an elevated PowerShell window for observation.

```powershell
Get-NetAdapter -IncludeHidden | Format-Table Name, ifIndex, Status
Get-NetRoute -AddressFamily IPv4 -DestinationPrefix 0.0.0.0/0 |
  Format-Table InterfaceAlias, InterfaceIndex, RouteMetric
Get-NetIPInterface -AddressFamily IPv4 | Format-Table InterfaceAlias, InterfaceMetric, Dhcp
Get-NetIPAddress -AddressFamily IPv4
Get-DnsClientServerAddress -AddressFamily IPv4
Get-DnsClientServerAddress -AddressFamily IPv6
netsh interface ipv4 show dnsservers
```

## Launch and interface selection

- [ ] Verify the checksum, extract the full ZIP and launch on a machine without developer tools or separately installed runtimes. Cancel UAC and check that the app does not open. Relaunch and approve.
- [ ] Check the fixed window, keyboard navigation, icon tooltips, light and dark themes, and 100% and 150% scaling. Confirm that scrolling exposes all controls and long results.
- [ ] Compare active physical, virtual and VPN interfaces with Windows. Check the default marker and startup selection against the default route with the lowest combined route and interface metric.
- [ ] Connect and disconnect a VPN. Check automatic refresh, preservation of a still-active selection and fallback when it disappears. Check a network without a default route and a disconnected machine.
- [ ] Change DNS externally in Windows Settings. Check that the mode, ordered addresses and match update within the next polling interval. Test manual, automatic, mixed and identical configurations.

## Providers and input

- [ ] Check the five defaults and alphabetical order. Add, edit and delete a provider, cancel a deletion, then restart. Verify persistence and that provider actions leave system DNS untouched.
- [ ] Rename a default, delete another and restore missing defaults. Verify the renamed and custom entries survive. Reject case-insensitive duplicates.
- [ ] Back up providers.json, replace it with invalid JSON and restart. Check the warning, disabled editing and preserved file. Restore the backup.
- [ ] Check read-only saved addresses. In Custom DNS, type partial input, paste, select, delete and undo. Check focus-loss errors and disabled Apply/Save for empty preferred, leading zeros, invalid octets and duplicate addresses. Check trimming and a blank alternate.
- [ ] Save custom addresses as a provider. Check that selection alone leaves system DNS untouched.

## DNS operations

- [ ] Preview Google, then apply. Confirm manual mode and ordered IPv4 addresses with Windows commands. Check verification feedback, disabled Apply for an exact match and cache flush feedback.
- [ ] Apply unsaved custom DNS with one address. Check that the old alternate disappears. Reverse a two-server list externally and check that Custom DNS is selected.
- [ ] Reset to DHCP. Confirm automatic mode, effective addresses and disabled Reset. Check cache flush feedback.
- [ ] Populate the resolver cache with a lookup, inspect it with `Get-DnsClientCache`, then use Flush Cache and check that the cached entry clears. Background lookups can repopulate entries.
- [ ] Select All active interfaces and expand details. Verify that Apply and Reset list every target and warn about VPN DNS. Cancel both and compare settings.
- [ ] Confirm a batch change. Check each outcome and the summary. Repeat while disconnecting a test VPN after confirmation to exercise partial failure. Check that successful writes persist and that cache failures are reported separately if encountered.
- [ ] Compare IPv6 DNS, IPv4 addresses, gateways, routes and DHCP assignment before and after each operation with stable links. Restore the original DNS mode and ordered servers on every test adapter.
