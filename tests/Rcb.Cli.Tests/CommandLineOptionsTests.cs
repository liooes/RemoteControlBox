using System.Globalization;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;

namespace Rcb.Cli.Tests;

/// <summary>命令行解析的单元测试（不触碰任何设备）。</summary>
public sealed class CommandLineOptionsTests
{
    [Fact]
    public void NoArguments_MapsToHelp()
    {
        Assert.True(CommandLineOptions.TryParse([], out var options, out var error));
        Assert.Null(error);
        Assert.Equal("help", options.Command);
    }

    [Theory]
    [InlineData("-h")]
    [InlineData("--help")]
    [InlineData("help")]
    public void HelpAliases_MapToHelp(string argument)
    {
        Assert.True(CommandLineOptions.TryParse([argument], out var options, out _));
        Assert.Equal("help", options.Command);
    }

    [Fact]
    public void ConnectionOptions_AreParsed()
    {
        var arguments = new[]
        {
            "read",
            "--port", "COM4",
            "--baud", "19200",
            "--databits", "7",
            "--parity", "even",
            "--stopbits", "one",
            "--addr", "17",
            "--timeout", "800",
            "--retries", "0",
            "--rated-voltage", "24.5",
            "--rated-current", "500",
            "--json",
            "--verbose",
        };

        Assert.True(CommandLineOptions.TryParse(arguments, out var options, out var error));
        Assert.Null(error);
        Assert.Equal("read", options.Command);
        Assert.Equal("COM4", options.PortName);
        Assert.Equal(19200, options.BaudRate);
        Assert.Equal(7, options.DataBits);
        Assert.Equal("Even", options.Parity.ToString());
        Assert.Equal("One", options.StopBits.ToString());
        Assert.Equal(17, options.SlaveAddress);
        Assert.Equal(800, options.TimeoutMilliseconds);
        Assert.Equal(0, options.Retries);
        Assert.Equal(24.5, options.RatedVoltage);
        Assert.Equal(500d, options.RatedCurrent);
        Assert.True(options.Json);
        Assert.True(options.Verbose);
    }

    [Fact]
    public void Defaults_MatchDeviceFactorySettings()
    {
        Assert.True(CommandLineOptions.TryParse(["read", "--port", "COM1"], out var options, out _));

        Assert.Equal(9600, options.BaudRate);
        Assert.Equal(8, options.DataBits);
        Assert.Equal("None", options.Parity.ToString());
        Assert.Equal("Two", options.StopBits.ToString());
        Assert.Equal(1, options.SlaveAddress);
        Assert.Equal(12d, options.RatedVoltage);
        Assert.Equal(1000d, options.RatedCurrent);
        Assert.False(options.Demo);
        Assert.False(options.StandardCoil);
    }

    [Theory]
    [InlineData("--addr", "0")]
    [InlineData("--addr", "248")]
    [InlineData("--databits", "9")]
    [InlineData("--baud", "0")]
    [InlineData("--timeout", "0")]
    [InlineData("--retries", "-1")]
    [InlineData("--interval", "5")]
    public void OutOfRangeValues_AreRejected(string name, string value)
    {
        Assert.False(CommandLineOptions.TryParse(["read", "--port", "COM1", name, value], out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void MissingValue_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["read", "--port"], out _, out var error));
        Assert.Contains("需要一个取值", error, StringComparison.Ordinal);
    }

    [Fact]
    public void NonNumericValue_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["read", "--port", "COM1", "--baud", "fast"], out _, out var error));
        Assert.Contains("需要一个整数", error, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownCommand_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["frobnicate"], out _, out var error));
        Assert.Contains("未知命令", error, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownOption_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["read", "--port", "COM1", "--turbo"], out _, out var error));
        Assert.Contains("未知参数", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DeviceCommandWithoutPort_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["read"], out _, out var error));
        Assert.Contains("--port", error, StringComparison.Ordinal);
    }

    [Fact]
    public void DemoModeDoesNotRequirePort()
    {
        Assert.True(CommandLineOptions.TryParse(["read", "--demo"], out var options, out var error));
        Assert.Null(error);
        Assert.True(options.Demo);
        Assert.Null(options.PortName);
    }

    [Fact]
    public void SetWithoutAnyValue_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["set", "--port", "COM1"], out _, out var error));
        Assert.Contains("至少", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ModeWithoutValue_IsRejected()
    {
        Assert.False(CommandLineOptions.TryParse(["mode", "--port", "COM1"], out _, out var error));
        Assert.Contains("--mode", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("voltage", RegulationMode.Voltage)]
    [InlineData("CV", RegulationMode.Voltage)]
    [InlineData("current", RegulationMode.Current)]
    [InlineData("cc", RegulationMode.Current)]
    [InlineData("稳流", RegulationMode.Current)]
    public void ModeAliases_AreAccepted(string text, RegulationMode expected)
    {
        Assert.True(CommandLineOptions.TryParse(["mode", "--port", "COM1", "--mode", text], out var options, out var error));
        Assert.Null(error);
        Assert.Equal(expected, options.Mode);
    }

    [Fact]
    public void SoftStartAboveLimit_IsRejected()
    {
        var value = (RcbMap.MaxSoftStartSeconds + 1).ToString(CultureInfo.InvariantCulture);
        Assert.False(CommandLineOptions.TryParse(["set", "--port", "COM1", "--soft-start", value], out _, out var error));
        Assert.Contains("软启动", error, StringComparison.Ordinal);
    }
}