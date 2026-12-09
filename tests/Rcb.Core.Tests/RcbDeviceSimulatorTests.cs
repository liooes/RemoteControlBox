using Rcb.Core.Devices;
using Rcb.Core.Protocol;

namespace Rcb.Core.Tests;

/// <summary>
/// 端到端自测：RcbClient ↔ 内置模拟器。覆盖"启动→读数→改写设定值→停止"的完整闭环，
/// 不依赖任何硬件，可在 CI 里跑。
/// </summary>
public class RcbDeviceSimulatorTests
{
    private static RcbClient CreateClient(RcbDeviceSimulator simulator, double ratedVoltage = 12, double ratedCurrent = 1000) =>
        new(simulator, new RcbClientOptions
        {
            SlaveAddress = 1,
            RatedVoltage = ratedVoltage,
            RatedCurrent = ratedCurrent,
            Timeout = TimeSpan.FromSeconds(1),
            Retries = 0,
        });

    [Fact]
    public async Task FreshDevice_IsStopped_AndReadsZero()
    {
        await using var simulator = new RcbDeviceSimulator(addRipple: false);
        await simulator.OpenAsync();
        await using var client = CreateClient(simulator);

        var snapshot = await client.ReadSnapshotAsync();

        Assert.False(snapshot.IsRunning);
        Assert.Equal(0, snapshot.Voltage);
        Assert.Equal(0, snapshot.Current);
    }

    [Fact]
    public async Task StartThenMeasure_ReturnsSetpoints()
    {
        await using var simulator = new RcbDeviceSimulator(addRipple: false);
        await simulator.OpenAsync();
        await using var client = CreateClient(simulator);

        await client.WriteSetpointsAsync(6, 250, 30);
        await client.StartAsync();

        var snapshot = await client.ReadSnapshotAsync();

        Assert.True(snapshot.IsRunning);
        Assert.Equal(6.0, snapshot.Voltage, 3);
        Assert.Equal(250.0, snapshot.Current, 3);
        Assert.True(simulator.IsRunning);
    }

    [Fact]
    public async Task Stop_ReturnsToZeroOutput()
    {
        await using var simulator = new RcbDeviceSimulator(addRipple: false);
        await simulator.OpenAsync();
        await using var client = CreateClient(simulator);

        await client.WriteSetpointsAsync(6, 250, 0);
        await client.StartAsync();
        await client.StopAsync();

        var snapshot = await client.ReadSnapshotAsync();

        Assert.False(snapshot.IsRunning);
        Assert.Equal(0, snapshot.Voltage);
        Assert.Equal(0, snapshot.Current);
    }

    [Fact]
    public async Task SetRegulationMode_IsRememberedByDevice()
    {
        await using var simulator = new RcbDeviceSimulator(addRipple: false);
        await simulator.OpenAsync();
        await using var client = CreateClient(simulator);

        await client.SetRegulationModeAsync(RegulationMode.Current);

        Assert.Equal(RegulationMode.Current, simulator.Mode);
    }

    [Fact]
    public async Task WrongSlaveAddress_TimesOut()
    {
        await using var simulator = new RcbDeviceSimulator(slaveAddress: 1, addRipple: false);
        await simulator.OpenAsync();

        var options = new RcbClientOptions
        {
            SlaveAddress = 2,
            Timeout = TimeSpan.FromMilliseconds(100),
            Retries = 0,
        };

        await using var client = new RcbClient(simulator, options);

        await Assert.ThrowsAsync<RcbTimeoutException>(() => client.ReadSnapshotAsync());
    }

    [Fact]
    public async Task SoftStartAboveLimit_IsRejectedByDevice()
    {
        await using var simulator = new RcbDeviceSimulator(addRipple: false);
        await simulator.OpenAsync();

        // 绕过客户端的前置校验，直接把 4000 秒发到设备，验证设备侧的异常应答路径
        var request = RcbRequest.WriteSingleRegister(0x01, RcbMap.SoftStartAddress, 4000);
        var response = await simulator.ExchangeAsync(request, TimeSpan.FromSeconds(1));

        var exception = Assert.Throws<RcbDeviceException>(
            () => RcbResponse.Validate(request, response));

        Assert.Equal(0x03, exception.ExceptionCode);
    }
}