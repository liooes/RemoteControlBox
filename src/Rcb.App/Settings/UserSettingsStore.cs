using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Rcb.App.Settings;

/// <summary>用户设置的读写入口。</summary>
public interface IUserSettingsStore
{
    /// <summary>当前生效的设置（只读用途，修改请先 Clone 再 Save）。</summary>
    AppSettings Current { get; }

    /// <summary>保存设置（原子写入，写失败不会破坏原文件）。</summary>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}

/// <summary>
/// 把用户设置保存到 <c>%APPDATA%\Rcb\settings.json</c>。
/// </summary>
/// <remarks>
/// 选择 %APPDATA% 而不是 exe 目录，是为了避免装在 Program Files 时因权限问题写不进去
/// （原版用 App.config 存额定值与密码，装在 Program Files 下会直接抛异常）。
/// </remarks>
public sealed class UserSettingsStore : IUserSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ILogger<UserSettingsStore> _logger;
    private readonly AppSettings _defaults;

    /// <summary>创建设置存储，并在构造时同步加载一次（文件很小）。</summary>
    public UserSettingsStore(AppSettings defaults, ILogger<UserSettingsStore> logger)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        _defaults = defaults.Clone();
        _logger = logger;
        Current = Load();
    }

    /// <inheritdoc />
    public AppSettings Current { get; private set; }

    /// <summary>设置文件所在目录。</summary>
    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rcb");

    /// <summary>设置文件完整路径。</summary>
    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    /// <inheritdoc />
    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Calibration.Validate();
        settings.Polling.Validate();

        Directory.CreateDirectory(SettingsDirectory);
        var json = JsonSerializer.Serialize(settings, SerializerOptions);
        var tempPath = SettingsFilePath + ".tmp";

        await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);

        // 先写临时文件再替换，避免写入过程中断电/崩溃导致设置文件损坏
        File.Move(tempPath, SettingsFilePath, overwrite: true);

        Current = settings;
        _logger.LogInformation("设置已保存：{Path}", SettingsFilePath);
    }

    private AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                _logger.LogInformation("未找到设置文件，使用默认值：{Path}", SettingsFilePath);
                return _defaults.Clone();
            }

            var json = File.ReadAllText(SettingsFilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (loaded is null)
            {
                _logger.LogWarning("设置文件内容为空，回退到默认值。");
                return _defaults.Clone();
            }

            loaded.Calibration.Validate();
            loaded.Polling.Validate();
            return loaded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            // 文件损坏或权限不足时不让程序起不来：备份后回退默认值
            _logger.LogError(ex, "读取设置失败，已回退到默认值。");
            TryBackupBrokenFile();
            return _defaults.Clone();
        }
    }

    private void TryBackupBrokenFile()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return;
            }

            var backup = $"{SettingsFilePath}.broken-{DateTime.Now:yyyyMMddHHmmss}";
            File.Move(SettingsFilePath, backup, overwrite: true);
            _logger.LogWarning("已把损坏的设置文件备份为 {Backup}", backup);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "备份损坏的设置文件失败，已忽略。");
        }
    }
}