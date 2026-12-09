using System.IO.Ports;
using Rcb.Core.Protocol;
using Rcb.Serial;

namespace Rcb.Serial.Tests;

/// <summary>串口参数校验与传输层前置条件（不依赖真实硬件）。</summary>
public class SerialConnectionSettingsTests
{
    private static SerialConnectionSettings Valid() => new()
    {
        PortName = "COM4",
        BaudRate = 9600,
        DataBits = 8,
        Parity = Parity.None,
        StopBits = StopBits.Two,
        SlaveAddress = 1,
    };

    [Fact]
    public void Validate_AcceptsDeviceDefaults()
    {
        var settings = Valid();

        settings.Validate();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_RejectsEmptyPortName(string portName)
    {
        var settings = Valid();
        settings.PortName = portName;

        Assert.Throws<ArgumentException>(() => settings.Validate());
    }

    /// <summary>1.5 位停止位在 Windows 上只能配 5 位数据位，SerialPort 会抛异常，应提前拦截。</summary>
    [Fact]
    public void Validate_RejectsIllegalDataBitsStopBitsCombination()
    {
        var settings = Valid();
        settings.DataBits = 8;
        settings.StopBits = StopBits.OnePointFive;

        Assert.Throws<ArgumentException>(() => settings.Validate());
    }

    /// <summary>设备实际使用的 8 位数据位 + 2 位停止位必须被接受。</summary>
    [Fact]
    public void Validate_AcceptsDeviceCombination8N2()
    {
        var settings = Valid();

        settings.Validate();

        Assert.Equal(8, settings.DataBits);
        Assert.Equal(StopBits.Two, settings.StopBits);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(248)]
    public void Validate_RejectsInvalidSlaveAddress(byte address)
    {
        var settings = Valid();
        settings.SlaveAddress = address;

        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(9)]
    public void Validate_RejectsIllegalDataBits(int dataBits)
    {
        var settings = Valid();
        settings.DataBits = dataBits;

        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Validate());
    }

    /// <summary>Clone 必须是深拷贝，避免界面改动污染正在使用的连接参数。</summary>
    [Fact]
    public void Clone_ProducesIndependentCopy()
    {
        var settings = Valid();
        var copy = settings.Clone();

        copy.PortName = "COM9";

        Assert.Equal("COM4", settings.PortName);
        Assert.Equal("COM9", copy.PortName);
    }

    /// <summary>原版波特率下拉里的 "43000" 是笔误，清单里不应再出现。</summary>
    [Fact]
    public void CommonBaudRates_DoNotContainTypo()
    {
        Assert.DoesNotContain(43000, SerialPortCatalog.CommonBaudRates);
        Assert.Contains(9600, SerialPortCatalog.CommonBaudRates);
    }
}

/// <summary>串口传输层在不接硬件时的行为。</summary>
public class SerialPortTransportTests
{
    private static SerialConnectionSettings Settings() => new()
    {
        PortName = "COM99", // 不存在的端口，仅用于构造，不实际打开
        BaudRate = 9600,
        DataBits = 8,
        Parity = Parity.None,
        StopBits = StopBits.Two,
    };

    /// <summary>构造时就校验参数，避免带着错误配置运行到现场。</summary>
    [Fact]
    public void Constructor_ValidatesSettings()
    {
        var settings = Settings();
        settings.PortName = string.Empty;

        Assert.Throws<ArgumentException>(() => new SerialPortTransport(settings));
    }

    /// <summary>未打开就发数据，应立刻报错而不是静默失败。</summary>
    [Fact]
    public async Task ExchangeAsync_Throws_WhenNotOpen()
    {
        await using var transport = new SerialPortTransport(Settings());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => transport.ExchangeAsync(new byte[8], TimeSpan.FromMilliseconds(10)));
    }

    /// <summary>重复释放不应抛异常（应用退出时会多次触发关闭流程）。</summary>
    [Fact]
    public async Task DisposeAsync_IsIdempotent()
    {
        var transport = new SerialPortTransport(Settings());

        await transport.DisposeAsync();
        await transport.DisposeAsync();

        Assert.False(transport.IsOpen);
    }

    /// <summary>打开不存在的串口应抛出语义明确的连接异常。</summary>
    [Fact]
    public async Task OpenAsync_ThrowsConnectionException_ForMissingPort()
    {
        await using var transport = new SerialPortTransport(Settings());

        var exception = await Assert.ThrowsAsync<RcbConnectionException>(() => transport.OpenAsync());

        Assert.Contains("COM99", exception.Message, StringComparison.Ordinal);
    }
}