# WinDns

- Use C# 14 and .NET 10. Keep portable behavior in WinDns.Core and Windows interop in WinDns behind INetwork.
- Use CommunityToolkit.Mvvm, native WinUI controls, compiled bindings and theme resources. Keep dialogs and window lifecycle in the view.
- Preserve IPv6 DNS, IP addressing, routing and DHCP assignment. Require explicit user action for writes and confirmation for all-interface changes.
- Use fake network integrations and temporary provider files in tests. Never change host or CI network settings during automated checks.
- Run `dotnet test WinDns.Tests -c Release` locally. Use the Windows workflow for XAML compilation and publishing. Report the actual SDK, runtime and verification results.
- Keep the x64 deployment unpackaged and self-contained. Check WINDOWS-TESTING.md for live validation. Obtain authorization before pushing tags or creating releases.
- Record user-visible changes under `## Unreleased` in CHANGELOG.md. For a release, insert `## vMAJOR.MINOR.PATCH` immediately below it and move the notes there. Keep published sections intact.
- Write commit messages with an imperative Conventional Commits subject, a blank line, and a concise body covering the changes, rationale and verification limits. End with a blank line and `Co-authored-by: OpenAI Codex (Agent mode, GPT-6, CLI 0.180.0) <codex@openai.com>`. Update the mode, model and CLI version to match the session.
