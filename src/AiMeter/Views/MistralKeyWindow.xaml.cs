using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using AiMeter.Interop;
using AiMeter.Services;
using Microsoft.Extensions.Logging;

namespace AiMeter.Views;

/// <summary>
/// Validates and stores a Mistral API key. Nothing is persisted unless the billing endpoint
/// answers 200, so the Settings row never claims a key that cannot fetch usage.
/// </summary>
public partial class MistralKeyWindow : Window
{
    private readonly IMistralSession _session;
    private readonly IMistralApiClient _apiClient;
    private readonly ILogger<MistralKeyWindow>? _logger;
    private bool _saving;

    public MistralKeyWindow(IMistralSession session, IMistralApiClient apiClient,
        ILogger<MistralKeyWindow>? logger = null)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => DarkTitleBar.ApplyToHwnd(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => KeyBox.Focus();
        _session = session;
        _apiClient = apiClient;
        _logger = logger;
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saving) return;

        var apiKey = KeyBox.Password.Trim();
        if (apiKey.Length == 0)
        {
            ShowError("Enter a Mistral API key.");
            return;
        }

        SetSaving(true);
        try
        {
            var (status, _) = await _apiClient.GetAsync(MistralApiClient.BudgetPath, apiKey);

            switch (status)
            {
                case 200:
                    try
                    {
                        _session.Store(apiKey);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Could not save the Mistral API key");
                        ShowError("Could not save the key. Check that your Windows profile is writable and try again.");
                        return;
                    }

                    DialogResult = true;
                    return;

                case 401:
                    ShowError("Mistral rejected this API key.");
                    return;

                case 403:
                    ShowError("This key works, but it lacks the see_org_inference_usage permission. " +
                              "Grant it in the Admin Panel or create a key that has it.");
                    return;

                case 404:
                    ShowError("The billing API is not available for this account.");
                    return;

                default:
                    ShowError($"Mistral returned HTTP {status}.");
                    return;
            }
        }
        catch (Exception ex)
        {
            // Do not include the key in the log message or exception data.
            _logger?.LogWarning(ex, "Could not validate the Mistral API key");
            ShowError("Could not reach Mistral. Check the connection and try again.");
        }
        finally
        {
            SetSaving(false);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void SetSaving(bool saving)
    {
        _saving = saving;
        SaveButton.IsEnabled = !saving;
        SaveButton.Content = saving ? "Checking…" : "Save";
        KeyBox.IsEnabled = !saving;
    }

    private void ShowError(string message) => StatusText.Text = message;
}
