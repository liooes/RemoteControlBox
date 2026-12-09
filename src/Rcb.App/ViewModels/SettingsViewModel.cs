using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Rcb.App.Security;
using Rcb.App.Settings;
using Rcb.Core.Protocol;

namespace Rcb.App.ViewModels;

/// <summary>设置窗口的 ViewModel：标定参数 + 修改权限。</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IUserSettingsStore _store;
    private readonly ICredentialService _credentials;
    private readonly ILogger<SettingsViewModel> _logger;

    [ObservableProperty]
    private string _ratedVoltageText = string.Empty;

    [ObservableProperty]
    private string _ratedCurrentText = string.Empty;

    [ObservableProperty]
    private string _passwordInput = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetPasswordCommand))]
    private bool _isUnlocked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordHint))]
    private bool _hasPassword;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    /// <summary>创建设置 ViewModel。</summary>
    public SettingsViewModel(
        IUserSettingsStore store,
        ICredentialService credentials,
        ILogger<SettingsViewModel> logger)
    {
        _store = store;
        _credentials = credentials;
        _logger = logger;

        var calibration = store.Current.Calibration;
        RatedVoltageText = calibration.RatedVoltage.ToString("F2", CultureInfo.CurrentCulture);
        RatedCurrentText = calibration.RatedCurrent.ToString("F2", CultureInfo.CurrentCulture);
        HasPassword = credentials.HasPassword;
    }

    /// <summary>请求关闭窗口（参数为 DialogResult）。</summary>
    public event EventHandler<bool>? RequestClose;

    /// <summary>密码区提示文案。</summary>
    public string PasswordHint => HasPassword
        ? "修改额定电压/电流需要输入管理员密码。"
        : "首次使用请先设置一个管理员密码（至少 4 位），用于保护标定参数。";

    /// <summary>解锁按钮文案。</summary>
    public string UnlockButtonText => HasPassword ? "解锁" : "设置密码";

    /// <summary>解锁或首次设置密码。</summary>
    [RelayCommand]
    private void SubmitPassword()
    {
        var password = PasswordInput;

        if (!HasPassword)
        {
            try
            {
                _credentials.SetPassword(password);
                HasPassword = true;
                IsUnlocked = true;
                OnPropertyChanged(nameof(UnlockButtonText));
                SetStatus("密码已设置，标定参数已解锁。", isError: false);
                _logger.LogInformation("已设置管理员密码。");
            }
            catch (ArgumentException ex)
            {
                SetStatus(ex.Message, isError: true);
            }

            return;
        }

        if (_credentials.Verify(password))
        {
            IsUnlocked = true;
            SetStatus("验证通过。", isError: false);
        }
        else
        {
            SetStatus("密码错误，请重试。", isError: true);
        }
    }

    /// <summary>重置密码（需已解锁）。</summary>
    [RelayCommand(CanExecute = nameof(IsUnlocked))]
    private void ResetPassword()
    {
        try
        {
            _credentials.SetPassword(PasswordInput);
            SetStatus("密码已更新。", isError: false);
        }
        catch (ArgumentException ex)
        {
            SetStatus(ex.Message, isError: true);
        }
    }

    /// <summary>保存标定参数。</summary>
    [RelayCommand(CanExecute = nameof(IsUnlocked))]
    private async Task SaveAsync()
    {
        if (!TryParsePositive(RatedVoltageText, out var voltage))
        {
            SetStatus("额定电压必须是大于 0 的数字。", isError: true);
            return;
        }

        if (!TryParsePositive(RatedCurrentText, out var current))
        {
            SetStatus("额定电流必须是大于 0 的数字。", isError: true);
            return;
        }

        if (voltage > RcbMap.FullScale || current > RcbMap.FullScale)
        {
            SetStatus($"额定值不能超过满量程 {RcbMap.FullScale}（协议为 12 位量化，超过后精度会失真）。", isError: true);
            return;
        }

        try
        {
            var settings = _store.Current.Clone();
            settings.Calibration.RatedVoltage = voltage;
            settings.Calibration.RatedCurrent = current;

            await _store.SaveAsync(settings).ConfigureAwait(true);

            _logger.LogInformation("标定参数已更新：{Voltage} V / {Current} A", voltage, current);
            RequestClose?.Invoke(this, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogError(ex, "保存标定参数失败");
            SetStatus($"保存失败：{ex.Message}", isError: true);
        }
    }

    /// <summary>取消并关闭窗口。</summary>
    [RelayCommand]
    private void Cancel() => RequestClose?.Invoke(this, false);

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        HasError = isError;
    }

    private static bool TryParsePositive(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parsed = double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        return parsed && double.IsFinite(value) && value > 0;
    }
}