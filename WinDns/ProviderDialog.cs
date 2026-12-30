using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WinDns.Core;

namespace WinDns;

internal sealed partial class ProviderDialog : ContentDialog
{
    private readonly Guid id;
    private readonly TextBox name = new() { Header = "Name" };
    private readonly TextBox preferred = new() { Header = "Preferred DNS" };
    private readonly TextBox alternate = new() { Header = "Alternate DNS (optional)" };

    public Provider Value => new(id, name.Text, preferred.Text, alternate.Text);

    public ProviderDialog(IReadOnlyList<Provider> providers, Provider? provider)
    {
        var editing = provider != null && provider.Id != Guid.Empty;
        id = editing ? provider!.Id : Guid.NewGuid();
        Title = editing ? "Edit provider" : "Add provider";
        PrimaryButtonText = "Save";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        name.Text = provider?.Name ?? "";
        preferred.Text = provider?.Preferred ?? "";
        alternate.Text = provider?.Alternate ?? "";
        var panel = new StackPanel { Spacing = 8 };
        Content = panel;
        var fields = new[] { name, preferred, alternate };
        var errors = new TextBlock[fields.Length];
        var touched = new bool[fields.Length];

        void Validate()
        {
            string[] messages =
            [
                Validation.NameError(name.Text, id, providers),
                Validation.PreferredError(preferred.Text),
                Validation.AlternateError(preferred.Text, alternate.Text)
            ];
            IsPrimaryButtonEnabled = messages.All(m => m == "");
            for (var i = 0; i < fields.Length; i++)
                errors[i].Text = touched[i] ? messages[i] : "";
        }

        for (var i = 0; i < fields.Length; i++)
        {
            var index = i;
            var field = fields[index];
            AutomationProperties.SetAutomationId(field, $"ProviderField{index}");
            panel.Children.Add(field);
            errors[index] = new TextBlock { TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(errors[index]);
            field.TextChanged += (_, _) => Validate();
            field.LostFocus += (_, _) =>
            {
                touched[index] = true;
                Validate();
            };
        }
        Validate();
    }
}
