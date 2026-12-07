using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

/// <summary>The command lines and quoting every PowerShell window the app starts relies on.</summary>
public class PowerShellScriptTests
{
    [Theory]
    [InlineData("plain", "'plain'")]
    [InlineData("it's", "'it''s'")]
    [InlineData("it\u2019s", "'it\u2019\u2019s'")]
    [InlineData("say \"hi\"", "'say hi'")]
    [InlineData(@"C:\Users\O'Brien\Tunero (1).exe", @"'C:\Users\O''Brien\Tunero (1).exe'")]
    public void QuotesForPowerShell(string text, string expected) => Assert.Equal(expected, PowerShellScript.Quote(text));

    /// <summary>A quoted value never carries a double quote into a -Command, which refuses one.</summary>
    [Fact]
    public void AQuotedValueFitsACommand()
    {
        var args = PowerShellScript.Command($"Write-Host {PowerShellScript.Quote("say \"hi\"")}");
        Assert.Equal("-NoProfile -NonInteractive -Command \"Write-Host 'say hi'\"", args);
        Assert.Throws<ArgumentException>(() => PowerShellScript.Command("Write-Host \"hi\""));
        Assert.EndsWith(@"System32\WindowsPowerShell\v1.0\powershell.exe", PowerShellScript.ExePath, StringComparison.OrdinalIgnoreCase);
    }
}
