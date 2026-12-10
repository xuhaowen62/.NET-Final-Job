using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClassTetris.Core;

public readonly record struct RecordedMove(
    [property: JsonRequired] int Tick,
    [property: JsonRequired] int Board,
    [property: JsonRequired] GameAction Action);

public sealed record ReplayClip(
    [property: JsonRequired] int Version,
    [property: JsonRequired] int Seed,
    [property: JsonRequired] GameMode Mode,
    [property: JsonRequired] int EndTick,
    [property: JsonRequired] ImmutableArray<RecordedMove> Moves);

public static class ReplayFile
{
    public const int Version = 1;
    public const string Extension = "tetrisreplay";
    internal const int MaxMovesPerTick = 128;
    internal const int MaxMoves = 250_000;
    internal const int MaxTicks = 6 * 60 * 60 * GameRound.TicksPerSecond;
    private const long MaxFileBytes = 20 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters =
        {
            new JsonStringEnumConverter<GameMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<GameAction>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };

    public static ReplayClip Load(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > MaxFileBytes) throw new InvalidDataException("回放文件过大。");
        var clip = JsonSerializer.Deserialize<ReplayClip>(input, Json);
        Validate(clip);
        return clip!;
    }

    public static void Save(string path, ReplayClip clip)
    {
        Validate(clip);
        string fullPath = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".tetris-{Guid.NewGuid():N}.tmp");
        bool ownTemporary = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownTemporary = true;
                JsonSerializer.Serialize(output, clip, Json);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, fullPath, overwrite: true);
            ownTemporary = false;
        }
        finally
        {
            try { if (ownTemporary) File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static void Validate(ReplayClip? clip)
    {
        if (clip is null || clip.Version != Version)
            throw new InvalidDataException("不支持的回放版本。");
        if (!Enum.IsDefined(clip.Mode) || clip.EndTick < 0 || clip.EndTick > MaxTicks ||
            (clip.Mode == GameMode.Versus && clip.EndTick > GameRound.VersusTicks) ||
            clip.Moves.IsDefault || clip.Moves.Length > MaxMoves)
            throw new InvalidDataException("回放的模式或长度无效。");

        int previousTick = -1, movesAtTick = 0;
        foreach (var move in clip.Moves)
        {
            if (move.Tick < 0 || move.Tick < previousTick || move.Tick > clip.EndTick ||
                (move.Board != 0 && !(move.Board == 1 && clip.Mode == GameMode.Versus)) ||
                !Enum.IsDefined(move.Action))
                throw new InvalidDataException("回放含无效的操作记录。");
            if (move.Tick != previousTick) movesAtTick = 0;
            if (++movesAtTick > MaxMovesPerTick) throw new InvalidDataException("回放单步的操作过多。");
            previousTick = move.Tick;
        }
    }
}

public sealed class ReplayPlayback
{
    private readonly ReplayClip _clip;
    private int _next;

    public ReplayPlayback(ReplayClip clip)
    {
        ReplayFile.Validate(clip);
        _clip = clip;
        Round = new(clip.Mode, clip.Seed);
        PlayMoves();
    }

    public GameRound Round { get; private set; }
    public int EndTick => _clip.EndTick;
    public string? Fault { get; private set; }
    public bool Finished => Fault is not null || Round.Tick >= EndTick;

    public void Restart()
    {
        Round = new(_clip.Mode, _clip.Seed);
        _next = 0;
        Fault = null;
        PlayMoves();
    }

    public void Step()
    {
        if (Finished) return;
        Round.Step();
        PlayMoves();
    }

    private void PlayMoves()
    {
        while (_next < _clip.Moves.Length && _clip.Moves[_next].Tick == Round.Tick)
        {
            var move = _clip.Moves[_next++];
            if (Round.TryApply(move.Board, move.Action)) continue;
            Fault = $"回放在第 {Round.Tick} 步遇到无法复现的操作。";
            return;
        }
        if (Round.IsOver && Round.Tick < EndTick)
            Fault = "回放记录的时间长于实际对局。";
    }
}
