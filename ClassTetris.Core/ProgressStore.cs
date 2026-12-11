using System.Text.Json;

namespace ClassTetris.Core;

public sealed class ProgressStore(string directory)
{
    public const string FileName = "autosave.json";
    private readonly string _path = Path.Combine(directory, FileName);

    public (LiveRound? Round, string? Notice) Load()
    {
        try { return (LiveRound.Restore(ReplayFile.Load(_path)), null); }
        catch (FileNotFoundException) { return (null, null); }
        catch (DirectoryNotFoundException) { return (null, null); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            return (null, "上局进度已损坏、已结束或版本不兼容，可以开始新游戏。");
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return (null, "无法读取上局进度，请检查文件占用或目录权限。");
        }
    }

    public string? Save(LiveRound live)
    {
        if (live.Round.IsOver) return "不能保存已结束的对局。";
        try
        {
            var clip = live.Capture();
            Directory.CreateDirectory(directory);
            ReplayFile.Save(_path, clip);
            return null;
        }
        catch (InvalidDataException ex) { return ex.Message; }
        catch (Exception ex) when (IsFileError(ex))
        {
            return "无法保存本局进度，请检查文件占用或目录权限。";
        }
    }

    public string? Clear()
    {
        try { File.Delete(_path); }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (IsFileError(ex))
        {
            return "无法删除旧的进度存档，下次启动可能仍会看到旧进度。";
        }
        return null;
    }

    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or System.Security.SecurityException;
}
