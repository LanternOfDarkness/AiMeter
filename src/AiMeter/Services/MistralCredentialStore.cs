using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace AiMeter.Services;

/// <summary>
/// DPAPI-protected key file at <c>%AppData%\AiMeter\mistral.key</c>. The protected blob is
/// base64 text written via a temp file + move (the same crash-safe pattern as
/// <see cref="FileMetricCacheStore"/>). Only the current Windows user can decrypt it.
/// The key is never logged.
/// </summary>
public sealed class MistralCredentialStore : IMistralCredentialStore
{
    private const int MaxKeyLength = 512;

    private readonly string _filePath;
    private readonly ILogger<MistralCredentialStore>? _logger;
    private bool _readFailureLogged;

    public MistralCredentialStore(ILogger<MistralCredentialStore>? logger = null)
        : this(DefaultFilePath(), logger)
    {
    }

    public MistralCredentialStore(string filePath, ILogger<MistralCredentialStore>? logger = null)
    {
        _filePath = filePath;
        _logger = logger;
    }

    public bool HasKey => GetKey() is not null;

    public string? GetKey()
    {
        try
        {
            if (!File.Exists(_filePath)) return null;

            var protectedBytes = Convert.FromBase64String(File.ReadAllText(_filePath));
            var plainBytes = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null,
                DataProtectionScope.CurrentUser);
            var key = Encoding.UTF8.GetString(plainBytes).Trim();
            return key.Length == 0 ? null : key;
        }
        catch (Exception ex) when (ex is IOException or FormatException
                                       or CryptographicException or UnauthorizedAccessException)
        {
            if (!_readFailureLogged)
            {
                _readFailureLogged = true;
                _logger?.LogWarning("Could not read the saved Mistral API key; treating it as absent.");
            }
            return null;
        }
    }

    public void Save(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        var trimmed = apiKey.Trim();
        if (trimmed.Length > MaxKeyLength)
        {
            throw new ArgumentException($"A Mistral API key cannot exceed {MaxKeyLength} characters.", nameof(apiKey));
        }

        var protectedBytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(trimmed),
            optionalEntropy: null, DataProtectionScope.CurrentUser);

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = _filePath + ".tmp";
        File.WriteAllText(tempPath, Convert.ToBase64String(protectedBytes));
        File.Move(tempPath, _filePath, overwrite: true);
        _readFailureLogged = false;
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Could not delete the saved Mistral API key.");
        }
    }

    private static string DefaultFilePath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AiMeter", "mistral.key");
}
