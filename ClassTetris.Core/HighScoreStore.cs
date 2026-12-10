using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace ClassTetris.Core;

public readonly record struct HighScoreResult(long Score, string? Notice = null);

public sealed class HighScoreStore(string directory)
{
    public const string FileName = "highscore.xml";
    private readonly string _path = Path.Combine(directory, FileName);

    public HighScoreResult Load()
    {
        try { return Read(); }
        catch (Exception ex) when (IsFileError(ex))
        {
            return new(0, "高分存档无法读取，游戏仍可继续。");
        }
    }

    public HighScoreResult Save(long score)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(score);
        string? temporary = null;
        try
        {
            var old = Read();
            if (old.Notice is null && old.Score >= score) return old;

            Directory.CreateDirectory(directory);
            string candidate = Path.Combine(directory, $".highscore-{Guid.NewGuid():N}.tmp");
            using (var output = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporary = candidate;
                new XDocument(new XElement("HighScore", score)).Save(output);
                output.Flush(flushToDisk: true);
            }
            // Only replace the original after the new XML is fully written, on the same volume.
            File.Move(temporary, _path, overwrite: true);
            temporary = null;
            return new(score);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return new(score, "高分暂存在本次游戏中，存档可能被占用或不可写。");
        }
        finally
        {
            if (temporary is not null)
            {
                try { File.Delete(temporary); }
                catch (Exception ex) when (IsFileError(ex)) { /* Keep playing even when cleanup is denied. */ }
            }
        }
    }

    private HighScoreResult Read()
    {
        try
        {
            using var input = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = 4096
            });
            var root = XDocument.Load(reader).Root;
            if (root?.Name == "HighScore" && !root.HasElements &&
                long.TryParse(root.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long score))
                return new(score);
        }
        catch (FileNotFoundException) { return new(0); }
        catch (DirectoryNotFoundException) { return new(0); }
        catch (XmlException) { /* A damaged file can be replaced after a new record. */ }
        return new(0, "高分存档已损坏，取得新纪录后会重新写入。");
    }

    private static bool IsFileError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
