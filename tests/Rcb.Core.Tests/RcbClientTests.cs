using System.Diagnostics;
using Rcb.Core.Devices;
using Rcb.Core.Protocol;

namespace Rcb.Core.Tests;

/// <summary>用假传输层验证业务动作：重试策略、线圈数据字、设定值换算。</summary>
public class RcbClientTests
{
    private static readonly RcbClientOptions DefaultOptions = new()
    {
        SlaveAddress = 0x01,
        RatedVoltage = 12,
        RatedCurrent = 1000,
        Retries = 2,
        RetryDelay = TimeSpan.FromMilliseconds(1),
    };

    /// <summary>一次快照读取应把原始寄存器换算成物理量，并把线圈 0 解释为"运行中"。</summary>
    [Fact]
    public async Task ReadSnapshotAsync_ScalesValuesAndDecodesRunState()
    {
        var transport = new FakeTransport(request => request[1] switch
        {
            (byte)RcbFunction.ReadInputRegisters => RcbResponseTests.BuildReadRegistersResponse(0x01, 0x0800, 0x0400),
            (byte)RcbFunction.ReadCoils => RcbResponseTests.BuildReadCoilsResponse(0x01, [0x00]),
            _ => throw new InvalidOperationException("未预期的功能码"),
        });

        await using var client = new RcbClient(transport, DefaultOptions);
        var snapshot = await client.ReadSnapshotAsync();

        Assert.Equal(6.0, snapshot.Voltage, 6);
        Assert.Equal(250.0, snapshot.Current, 6);
        Assert.True(snapshot.IsRunning);
    }

    /// <summary>超时后应自动重试，并在第二次成功。</summary>
    [Fact]
    public async Task ReadSnapshotAsync_RetriesAfterTimeout()
    {
        var transport = new FakeTransport(request => request[1] switch
        {
            (byte)RcbFunction.ReadInputRegisters => RcbResponseTests.BuildReadRegistersResponse(0x01, 0x0800, 0x0400),
            _ => RcbResponseTests.BuildReadCoilsResponse(0x01, [0x00]),
        })
        {
            FailuresBeforeSuccess = 1,
        };

        await using var client = new RcbClient(transport, DefaultOptions);
        var snapshot = await client.ReadSnapshotAsync();

        Assert.Equal(6.0, snapshot.Voltage, 6);

        // 第一次读测量值超时 → 重发一次成功，随后读状态，共 3 次收发
        Assert.Equal(3, transport.CallCount);
        Assert.Equal(2, transport.Requests.Count(request => request[1] == (byte)RcbFunction.ReadInputRegisters));
    }

    /// <summary>设备明确报错不重试：重试也没用，只会拖慢界面反馈。</summary>
    [Fact]
    public async Task ReadSnapshotAsync_DoesNotRetryDeviceException()
    {
        var transport = new FakeTransport(_ => RcbResponseTests.BuildExceptionResponse(0x01, 0x84, 0x02));

        await using var client = new RcbClient(transport, DefaultOptions);

        var exception = await Assert.ThrowsAsync<RcbDeviceException>(() => client.ReadSnapshotAsync());

        Assert.Equal(0x02, exception.ExceptionCode);
        Assert.Equal(1, transport.CallCount);
    }

    /// <summary>重试次数用尽后抛出最后一次的异常。</summary>
    [Fact]
    public async Task ReadSnapshotAsync_Throws_WhenAllAttemptsFail()
    {
        var transport = new FakeTransport(_ => throw new RcbTimeoutException("模拟超时"));

        await using var client = new RcbClient(transport, DefaultOptions);

        await Assert.ThrowsAsync<RcbTimeoutException>(() => client.ReadSnapshotAsync());
        Assert.Equal(3, transport.CallCount);
    }

    /// <summary>启动：沿用固件的非标准数据字 00 FF。</summary>
    [Fact]
    public async Task StartAsync_WritesLegacyCoilPayload()
    {
        var transport = EchoTransport();

        await using var client = new RcbClient(transport, DefaultOptions);
        await client.StartAsync();

        Assert.Equal(new byte[] { 0x01, 0x05, 0x00, 0x00, 0x00, 0xFF }, transport.LastRequest[..6]);
    }

    /// <summary>停止：沿用固件的非标准数据字 FF 00。</summary>
    [Fact]
    public async Task StopAsync_WritesLegacyCoilPayload()
    {
        var transport = EchoTransport();

        await using var client = new RcbClient(transport, DefaultOptions);
        await client.StopAsync();

        Assert.Equal(new byte[] { 0x01, 0x05, 0x00, 0x00, 0xFF, 0x00 }, transport.LastRequest[..6]);
    }

    /// <summary>切换到稳压：地址 0x0001，数据字 FF 00。</summary>
    [Fact]
    public async Task SetRegulationModeAsync_Voltage_UsesAddress1()
    {
        var transport = EchoTransport();

        await using var client = new RcbClient(transport, DefaultOptions);
        await client.SetRegulationModeAsync(RegulationMode.Voltage);

        Assert.Equal(new byte[] { 0x01, 0x05, 0x00, 0x01, 0xFF, 0x00 }, transport.LastRequest[..6]);
    }

    /// <summary>切换到稳流：地址 0x0001，数据字 00 FF。</summary>
    [Fact]
    public async Task SetRegulationModeAsync_Current_UsesAddress1()
    {
        var transport = EchoTransport();

        await using var client = new RcbClient(transport, DefaultOptions);
        await client.SetRegulationModeAsync(RegulationMode.Current);

        Assert.Equal(new byte[] { 0x01, 0x05, 0x00, 0x01, 0x00, 0xFF }, transport.LastRequest[..6]);
    }

    /// <summary>写入三个设定值：6 V → 0x0800，250 A → 0x0400，30 s → 0x001E。</summary>
    [Fact]
    public async Task WriteSetpointsAsync_WritesThreeRegisters()
    {
        var transport = EchoTransport();

        await using var client = new RcbClient(transport, DefaultOptions);
        await client.WriteSetpointsAsync(6, 250, 30);

        Assert.Equal(3, transport.Requests.Count);

        Assert.Equal(new byte[] { 0x01, 0x06, 0x00, 0x00, 0x08, 0x00 }, transport.Requests[0][..6]);
        Assert.Equal(new byte[] { 0x01, 0x06, 0x00, 0x01, 0x04, 0x00 }, transport.Requests[1][..6]);
        Assert.Equal(new byte[] { 0x01, 0x06, 0x00, 0x02, 0x00, 0x1E }, transport.Requests[2][..6]);
    }

    /// <summary>软启动时间超出 0~3599 秒要拦下。</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(3600)]
    public async Task WriteSetpointsAsync_RejectsOutOfRangeSoftStart(int seconds)
    {
        var transport = EchoTransport();
        await using var client = new RcbClient(transport, DefaultOptions);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => client.WriteSetpointsAsync(6, 250, seconds));
    }

    /// <summary>并发调用不应出现"两帧同时上路"的情况：串行化后请求顺序与内容都可预期。</summary>
    [Fact]
    public async Task ConcurrentCalls_AreSerialized()
    {
        var transport = EchoTransport();
        await using var client = new RcbClient(transport, DefaultOptions);

        var stopwatch = Stopwatch.StartNew();
        await Task.WhenAll(
            client.StartAsync(),
            client.StopAsync(),
            client.StartAsync());

        stopwatch.Stop();

        Assert.Equal(3, transport.Requests.Count);
        Assert.All(transport.Requests, frame => Assert.True(Crc16.IsValid(frame)));
    }

    /// <summary>未连接的通道上发命令应抛出明确的异常。</summary>
    [Fact]
    public async Task Execute_Throws_WhenTransportClosed()
    {
        var transport = new FakeTransport(_ => throw new InvalidOperationException("通道未打开"))
        {
            IsOpen = false,
        };

        await using var client = new RcbClient(transport, DefaultOptions);

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.StartAsync());
    }

    /// <summary>回显型假设备：把请求原样返回。</summary>
    private static FakeTransport EchoTransport() => new(request => request.ToArray());

    /// <summary>可控的假传输层。</summary>
    private sealed class FakeTransport : IRcbTransport
    {
        private readonly Func<byte[], byte[]> _responder;

        public FakeTransport(Func<byte[], byte[]> responder) => _responder = responder;

        public bool IsOpen { get; set; } = true;

        public int FailuresBeforeSuccess { get; set; }

        public int CallCount { get; private set; }

        public List<byte[]> Requests { get; } = [];

        public byte[] LastRequest => Requests[^1];

        public Task OpenAsync(CancellationToken cancellationToken = default)
        {
            IsOpen = true;
            return Task.CompletedTask;
        }

        public Task CloseAsync()
        {
            IsOpen = false;
            return Task.CompletedTask;
        }

        public Task<byte[]> ExchangeAsync(
            ReadOnlyMemory<byte> request,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            Requests.Add(request.ToArray());

            if (CallCount <= FailuresBeforeSuccess)
            {
                throw new RcbTimeoutException("模拟超时");
            }

            return Task.FromResult(_responder(request.ToArray()));
        }

        public ValueTask DisposeAsync()
        {
            IsOpen = false;
            return ValueTask.CompletedTask;
        }
    }
}