using System;
using System.Collections.Generic;
using System.Windows;
using AiMeter.Managers;
using AiMeter.Services;
using AiMeter.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AiMeter.ViewModels;

/// <summary>
/// Builds the per-provider login rows shared by Settings and the first-launch wizard, so the
/// two surfaces cannot drift. Sessions and auth windows are resolved from the DI container.
/// </summary>
public static class AccountRowFactory
{
    public static IReadOnlyList<AccountRowViewModel> Create(IServiceProvider serviceProvider,
        IProviderManager providerManager, Window? owner = null)
    {
        void RefreshNow() => _ = providerManager.RefreshAsync();

        Window WithOwner(Window window)
        {
            if (owner is not null) window.Owner = owner;
            return window;
        }

        return new List<AccountRowViewModel>
        {
            new(serviceProvider.GetRequiredService<IClaudeSession>(),
                () => WithOwner(serviceProvider.GetRequiredService<AuthWindow>()),
                "Requires logging into Claude.ai to fetch web limits.", RefreshNow),
            new(serviceProvider.GetRequiredService<IOpenCodeSession>(),
                () => WithOwner(serviceProvider.GetRequiredService<OpenCodeAuthWindow>()),
                "Requires logging into opencode.ai to fetch usage.", RefreshNow),
            new(serviceProvider.GetRequiredService<IMistralSession>(),
                () => WithOwner(serviceProvider.GetRequiredService<MistralKeyWindow>()),
                "Enter a Mistral API key with the see_org_inference_usage permission (console.mistral.ai → API keys).",
                RefreshNow,
                loggedInActionText: "Remove key",
                signedOutStatus: "Status: No API key",
                signedInStatus: "Status: API key set ✔️",
                signedInNoteFormat: "Status: API key set · {0}",
                signedOutActionText: "Set API key"),
        };
    }
}
