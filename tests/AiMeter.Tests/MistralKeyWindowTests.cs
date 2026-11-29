using System;
using System.Threading;
using System.Windows.Controls;
using AiMeter.Tests.Fakes;
using AiMeter.Views;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class MistralKeyWindowTests
{
    [Fact]
    public void The_key_dialog_loads_its_xaml()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new MistralKeyWindow(new FakeMistralSession(), new FakeMistralApiClient());
                window.FindName("KeyBox").Should().BeOfType<PasswordBox>();
                window.FindName("SaveButton").Should().BeOfType<Button>();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        thread.Join(TimeSpan.FromSeconds(15)).Should().BeTrue("the dialog should load without hanging");
        error.Should().BeNull();
    }
}
