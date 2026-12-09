using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Rcb.App.Security;

/// <summary>标定参数的修改权限校验。</summary>
public interface ICredentialService
{
    /// <summary>是否已设置过密码。</summary>
    bool HasPassword { get; }

    /// <summary>校验密码。</summary>
    bool Verify(string password);

    /// <summary>设置（或重置）密码。</summary>
    void SetPassword(string password);
}

/// <summary>
/// 基于 PBKDF2-SHA256 的本地口令存储。
/// </summary>
/// <remarks>
/// 与原实现的区别：
/// <list type="bullet">
///   <item>不再硬编码超级密码（原版 <c>Login.xaml.cs</c> 里写着 "song"，反编译即可见）；</item>
///   <item>不再明文保存到 App.config，改为加盐慢哈希，文件泄露也无法直接还原出口令；</item>
///   <item>明确界定用途：这是"防止现场人员误改标定值"的软约束，不是对抗攻击者的安全边界，
///         真正的安全边界在设备侧。</item>
/// </list>
/// </remarks>
public sealed class Pbkdf2CredentialService : ICredentialService
{
    private const int DefaultIterations = 210_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int MinPasswordLength = 4;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly ILogger<Pbkdf2CredentialService> _logger;
    private readonly string _filePath;
    private CredentialFile? _credential;

    /// <summary>创建口令服务并加载已有凭据。</summary>
    public Pbkdf2CredentialService(ILogger<Pbkdf2CredentialService> logger)
    {
        _logger = logger;
        _filePath = Path.Combine(UserSettingsDirectory, "credentials.json");
        _credential = Load();
    }

    /// <inheritdoc />
    public bool HasPassword => _credential is not null;

    private static string UserSettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rcb");

    /// <inheritdoc />
    public bool Verify(string password)
    {
        if (_credential is null || string.IsNullOrEmpty(password))
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(_credential.Salt);
            var expected = Convert.FromBase64String(_credential.Hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                _credential.Iterations,
                HashAlgorithmName.SHA256,
                expected.Length);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException ex)
        {
            _logger.LogError(ex, "凭据文件格式损坏，无法校验密码。");
            return false;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">密码长度不足。</exception>
    public void SetPassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinPasswordLength)
        {
            throw new ArgumentException($"密码至少需要 {MinPasswordLength} 个字符。", nameof(password));
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            DefaultIterations,
            HashAlgorithmName.SHA256,
            HashBytes);

        var credential = new CredentialFile
        {
            Algorithm = "PBKDF2-SHA256",
            Iterations = DefaultIterations,
            Salt = Convert.ToBase64String(salt),
            Hash = Convert.ToBase64String(hash),
            UpdatedUtc = DateTimeOffset.UtcNow,
        };

        Save(credential);
        _credential = credential;
        _logger.LogInformation("管理员密码已更新。");
    }

    private CredentialFile? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return null;
            }

            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<CredentialFile>(json, SerializerOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogError(ex, "读取凭据文件失败，将视为未设置密码（可在设置界面重新设置）。");
            return null;
        }
    }

    private void Save(CredentialFile credential)
    {
        Directory.CreateDirectory(UserSettingsDirectory);
        var json = JsonSerializer.Serialize(credential, SerializerOptions);
        var tempPath = _filePath + ".tmp";

        File.WriteAllText(tempPath, json, Encoding.UTF8);
        File.Move(tempPath, _filePath, overwrite: true);
    }

    /// <summary>凭据文件结构。保留迭代次数，便于以后提高强度时平滑升级。</summary>
    private sealed class CredentialFile
    {
        public string Algorithm { get; set; } = "PBKDF2-SHA256";

        public int Iterations { get; set; } = DefaultIterations;

        public string Salt { get; set; } = string.Empty;

        public string Hash { get; set; } = string.Empty;

        public DateTimeOffset UpdatedUtc { get; set; }
    }
}