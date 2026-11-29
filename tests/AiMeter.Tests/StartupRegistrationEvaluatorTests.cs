using AiMeter.Services;
using FluentAssertions;
using Xunit;

namespace AiMeter.Tests;

public class StartupRegistrationEvaluatorTests
{
    private const string CurrentExe = @"C:\Program Files\AiMeter\AiMeter.exe";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    public void Missing_value_is_not_registered(string? runValue)
    {
        StartupRegistrationEvaluator.Evaluate(runValue, CurrentExe)
            .Should().Be(StartupRegistration.NotRegistered);
        StartupRegistrationEvaluator.ExtractPath(runValue).Should().BeNull();
    }

    [Theory]
    [InlineData(@"C:\AiMeter\AiMeter.exe", @"C:\AiMeter\AiMeter.exe")]
    [InlineData(@"C:\AiMeter\AiMeter.exe --minimized", @"C:\AiMeter\AiMeter.exe")]
    [InlineData("\"C:\\Program Files\\AiMeter\\AiMeter.exe\"", CurrentExe)]
    [InlineData("\"C:\\Program Files\\AiMeter\\AiMeter.exe\" --minimized", CurrentExe)]
    public void Value_pointing_at_this_exe_is_current(string runValue, string currentExe)
    {
        StartupRegistrationEvaluator.Evaluate(runValue, currentExe)
            .Should().Be(StartupRegistration.CurrentExe);
    }

    [Fact]
    public void Path_comparison_is_case_insensitive()
    {
        StartupRegistrationEvaluator.Evaluate(
                @"c:\aimeter\AIMETER.EXE", @"C:\AiMeter\AiMeter.exe")
            .Should().Be(StartupRegistration.CurrentExe);
    }

    [Fact]
    public void Value_pointing_at_another_path_is_other_path()
    {
        StartupRegistrationEvaluator.Evaluate(
                @"C:\Old\AiMeter.exe", CurrentExe)
            .Should().Be(StartupRegistration.OtherPath);
    }

    [Fact]
    public void ExtractPath_drops_quotes_and_arguments()
    {
        StartupRegistrationEvaluator.ExtractPath(
                "\"C:\\Program Files\\AiMeter\\AiMeter.exe\" --minimized")
            .Should().Be(CurrentExe);
        StartupRegistrationEvaluator.ExtractPath(
                @"C:\AiMeter\AiMeter.exe --minimized")
            .Should().Be(@"C:\AiMeter\AiMeter.exe");
    }

    [Fact]
    public void Null_current_exe_with_an_entry_keeps_other_path()
    {
        StartupRegistrationEvaluator.Evaluate(@"C:\AiMeter\AiMeter.exe", null)
            .Should().Be(StartupRegistration.OtherPath);
    }
}
