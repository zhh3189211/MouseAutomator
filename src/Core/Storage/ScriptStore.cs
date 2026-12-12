using System.Text.Json;
using System.Text.Json.Serialization;
using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Storage;

/// <summary>版本化脚本文件封装，Version 驱动迁移。</summary>
public sealed class ScriptFile
{
    public int FormatVersion { get; set; } = ScriptStore.CurrentFormatVersion;
    public Script? Script { get; set; }
}

/// <summary>版本化 JSON 存储。格式升级时新增迁移函数，不破坏旧脚本。</summary>
public sealed class ScriptStore
{
    public const int CurrentFormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public void Save(Script script, string path)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var file = new ScriptFile { FormatVersion = CurrentFormatVersion, Script = script };
        File.WriteAllText(path, JsonSerializer.Serialize(file, Options));
    }

    public Script Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("脚本文件不存在", path);
        }

        var file = JsonSerializer.Deserialize<ScriptFile>(File.ReadAllText(path), Options)
                   ?? throw new InvalidDataException("脚本文件为空或格式错误");

        if (file.Script is null)
        {
            throw new InvalidDataException("脚本文件缺少 Script 字段");
        }

        if (file.FormatVersion > CurrentFormatVersion)
        {
            throw new InvalidDataException(
                $"脚本格式版本 {file.FormatVersion} 高于当前支持的 {CurrentFormatVersion}，请升级程序");
        }

        return Migrate(file.Script, file.FormatVersion);
    }

    /// <summary>按源版本逐级迁移到当前版本。</summary>
    public static Script Migrate(Script script, int fromVersion)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (fromVersion < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fromVersion), "版本不能小于 1");
        }

        // v1 -> v2 的迁移在此追加；当前仅有 v1。
        script.Version = CurrentFormatVersion;
        return script;
    }
}
