using Rcb.Core.Protocol;

namespace Rcb.Core.Devices;

/// <summary>
/// 远控盒的行为级模拟器，实现 <see cref="IRcbTransport"/>，用于无硬件时演示界面、做端到端自测。
/// </summary>
/// <remarks>
/// 只实现主站实际用到的四个功能码（02/04/05/06），并按协议文档的寄存器表维护一份设备状态：
/// 启停、稳压/稳流、设定电压、设定电流、软启动时间。
/// 注意 <c>UseLegacyCoilPayload</c>：固件的线圈数据字不符合 Modbus 规范（启动 00 FF、停止 FF 00），
/// 模拟器跟随主站配置使用同一套约定，这样"上位机 ↔ 设备"的字节兼容性问题在模拟模式下同样能被发现。
/// </remarks>
public sealed class RcbDeviceSimulator : IRcbTransport
{
    private readonly object _sync = new();
    private readonly Random _random;
    private readonly byte _slaveAddress;
    private readonly bool _useLegacyCoilPayload;
    private ushort _setVoltageRaw;
    private ushort _setCurrentRaw;
    private ushort _softStartSeconds;
    private bool _running;
    private RegulationMode _mode = RegulationMode.Voltage;

    /// <summary>创建模拟器。</summary>
    /// <param name="slaveAddress">模拟设备的从站地址。</param>
    /// <param name="addRipple">是否在读数上叠加 ±1 LSB 抖动，让界面看起来"在跳"。</param>
    /// <param name="useLegacyCoilPayload">线圈数据字是否沿用固件的非标准约定。</param>
    public RcbDeviceSimulator(
        byte slaveAddress = 1,
        bool addRipple = true,
        bool useLegacyCoilPayload = true)
    {
        _slaveAddress = slaveAddress;
        _useLegacyCoilPayload = useLegacyCoilPayload;
        AddRipple = addRipple;
        _random = new Random(addRipple ? Environment.TickCount : 20180503);
    }

    /// <summary>是否叠加读数百抖动。</summary>
    public bool AddRipple { get; }

    /// <summary>模拟的设备应答延迟。</summary>
    public TimeSpan ResponseDelay { get; set; } = TimeSpan.FromMilliseconds(12);

    /// <summary>设备是否"通电"。</summary>
    public bool IsOpen { get; private set; }

    /// <summary>已收到的请求帧数量（便于测试断言）。</summary>
    public int RequestCount { get; private set; }

    /// <summary>设备当前是否处于运行状态。</summary>
    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                return _running;
            }
        }
    }

    /// <summary>当前稳压 / 稳流状态。</summary>
    public RegulationMode Mode
    {
        get
        {
            lock (_sync)
            {
                return _mode;
            }
        }
    }

    /// <summary>最近一次写入的软启动秒数。</summary>
    public ushort SoftStartSeconds
    {
        get
        {
            lock (_sync)
            {
                return _softStartSeconds;
            }
        }
    }

    /// <inheritdoc />
    public Task OpenAsync(CancellationToken cancellationToken = default)
    {
        IsOpen = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task CloseAsync()
    {
        IsOpen = false;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<byte[]> ExchangeAsync(
        ReadOnlyMemory<byte> request,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("模拟设备尚未打开。");
        }

        var frame = request.ToArray();
        if (!Crc16.IsValid(frame))
        {
            throw new RcbCrcException($"请求帧 CRC 校验失败：{Crc16.ToHexString(frame)}");
        }

        RequestCount++;

        if (ResponseDelay > TimeSpan.Zero)
        {
            await Task.Delay(ResponseDelay, cancellationToken).ConfigureAwait(false);
        }

        lock (_sync)
        {
            return Handle(frame);
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        IsOpen = false;
        return ValueTask.CompletedTask;
    }

    private byte[] Handle(ReadOnlySpan<byte> frame)
    {
        // 地址不匹配的设备在总线上保持沉默，主站应当等到超时
        if (frame[0] != _slaveAddress)
        {
            throw new RcbTimeoutException(
                $"从站 {_slaveAddress} 未响应地址 {frame[0]} 的请求（模拟总线无应答）。");
        }

        return frame[1] switch
        {
            (byte)RcbFunction.ReadCoils => HandleReadCoils(frame),
            (byte)RcbFunction.ReadInputRegisters => HandleReadInputRegisters(frame),
            (byte)RcbFunction.WriteSingleCoil => HandleWriteSingleCoil(frame),
            (byte)RcbFunction.WriteSingleRegister => HandleWriteSingleRegister(frame),
            var function => BuildException(function, 0x01),
        };
    }

    private byte[] HandleReadCoils(ReadOnlySpan<byte> frame)
    {
        var address = ReadUInt16(frame, 2);
        var count = ReadUInt16(frame, 4);

        if (address != RcbMap.RunStateAddress || count != 1)
        {
            return BuildException((byte)RcbFunction.ReadCoils, 0x02);
        }

        // 文档：0 = 运行，1 = 停止
        var bits = _running ? (byte)0x00 : (byte)0x01;
        return BuildResponse((byte)RcbFunction.ReadCoils, [bits]);
    }

    private byte[] HandleReadInputRegisters(ReadOnlySpan<byte> frame)
    {
        var address = ReadUInt16(frame, 2);
        var count = ReadUInt16(frame, 4);

        if (address != RcbMap.MeasurementStartAddress || count != 2)
        {
            return BuildException((byte)RcbFunction.ReadInputRegisters, 0x02);
        }

        var (voltage, current) = Measure();
        return BuildResponse(
            (byte)RcbFunction.ReadInputRegisters,
            [(byte)(voltage >> 8), (byte)(voltage & 0xFF), (byte)(current >> 8), (byte)(current & 0xFF)]);
    }

    private byte[] HandleWriteSingleCoil(ReadOnlySpan<byte> frame)
    {
        var address = ReadUInt16(frame, 2);
        var payload = ReadUInt16(frame, 4);

        // 启停：固件的非标准约定是 启动=00 FF、停止=FF 00；标准 Modbus 是 FF 00 / 00 00
        if (address == RcbMap.StartStopAddress)
        {
            var startPayload = _useLegacyCoilPayload ? RcbCoilValue.LegacyLow : RcbCoilValue.StandardOn;
            var stopPayload = _useLegacyCoilPayload ? RcbCoilValue.LegacyHigh : RcbCoilValue.StandardOff;

            if (payload == startPayload)
            {
                _running = true;
                return frame.ToArray();
            }

            if (payload == stopPayload)
            {
                _running = false;
                return frame.ToArray();
            }
        }

        // 稳压 / 稳流：稳压=FF 00，稳流在固件里是 00 FF（标准约定下为 00 00）
        if (address == RcbMap.RegulationModeAddress)
        {
            var currentPayload = _useLegacyCoilPayload ? RcbCoilValue.LegacyLow : RcbCoilValue.StandardOff;

            if (payload == RcbCoilValue.LegacyHigh)
            {
                _mode = RegulationMode.Voltage;
                return frame.ToArray();
            }

            if (payload == currentPayload)
            {
                _mode = RegulationMode.Current;
                return frame.ToArray();
            }
        }

        return BuildException((byte)RcbFunction.WriteSingleCoil, 0x02);
    }

    private byte[] HandleWriteSingleRegister(ReadOnlySpan<byte> frame)
    {
        var address = ReadUInt16(frame, 2);
        var value = ReadUInt16(frame, 4);

        switch (address)
        {
            case RcbMap.SetVoltageAddress:
                _setVoltageRaw = Clamp(value);
                return frame.ToArray();

            case RcbMap.SetCurrentAddress:
                _setCurrentRaw = Clamp(value);
                return frame.ToArray();

            case RcbMap.SoftStartAddress when value <= RcbMap.MaxSoftStartSeconds:
                _softStartSeconds = value;
                return frame.ToArray();

            // 软启动时间超过 3599 秒：回 Modbus 异常码 03（非法数据值）
            case RcbMap.SoftStartAddress:
                return BuildException((byte)RcbFunction.WriteSingleRegister, 0x03);

            default:
                return BuildException((byte)RcbFunction.WriteSingleRegister, 0x02);
        }
    }

    private (ushort Voltage, ushort Current) Measure() =>
        _running
            ? (Jitter(_setVoltageRaw), Jitter(_setCurrentRaw))
            : ((ushort)0, (ushort)0);

    private ushort Jitter(ushort raw)
    {
        if (!AddRipple || raw == 0)
        {
            return raw;
        }

        var offset = _random.Next(-1, 2);
        return Clamp((ushort)Math.Clamp(raw + offset, 0, RcbMap.FullScale));
    }

    private static ushort Clamp(ushort raw) => Math.Min(raw, (ushort)RcbMap.FullScale);

    private static ushort ReadUInt16(ReadOnlySpan<byte> frame, int offset) =>
        (ushort)((frame[offset] << 8) | frame[offset + 1]);

    private byte[] BuildResponse(byte function, byte[] data)
    {
        var frame = new byte[3 + data.Length + 2];
        frame[0] = _slaveAddress;
        frame[1] = function;
        frame[2] = (byte)data.Length;
        data.CopyTo(frame, 3);
        Crc16.Write(frame.AsSpan(0, 3 + data.Length), frame.AsSpan(3 + data.Length, 2));
        return frame;
    }

    private byte[] BuildException(byte function, byte exceptionCode)
    {
        var frame = new byte[5];
        frame[0] = _slaveAddress;
        frame[1] = (byte)(function | 0x80);
        frame[2] = exceptionCode;
        Crc16.Write(frame.AsSpan(0, 3), frame.AsSpan(3, 2));
        return frame;
    }
}