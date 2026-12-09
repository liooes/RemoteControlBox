namespace Rcb.Core.Devices;

/// <summary>
/// 传输层抽象：只负责"发一帧、收一帧"，不关心协议语义。
/// </summary>
/// <remarks>
/// 把串口细节隔离在这层之后，协议与业务逻辑就可以用假传输层做单元测试（见 tests/Rcb.Core.Tests）。
/// </remarks>
public interface IRcbTransport : IAsyncDisposable
{
    /// <summary>底层通道是否已就绪。</summary>
    bool IsOpen { get; }

    /// <summary>打开通道。</summary>
    Task OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>关闭通道。</summary>
    Task CloseAsync();

    /// <summary>
    /// 发送一帧并等待完整应答帧。
    /// </summary>
    /// <param name="request">已带 CRC 的完整请求帧。</param>
    /// <param name="timeout">单次应答超时时间。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>收到的完整应答帧（已按协议长度切好，未必通过 CRC 校验，由上层校验）。</returns>
    Task<byte[]> ExchangeAsync(
        ReadOnlyMemory<byte> request,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}