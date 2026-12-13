using System.Collections.Immutable;

namespace ClassTetris.Core;

public enum GameMode { Solo, Versus, Spectate }
public enum MatchOutcome { PlayerWin, AiWin, Draw }

public sealed class GameRound
{
    public const int StepMs = 20;
    public const int TicksPerSecond = 1000 / StepMs;
    public const int VersusSeconds = 90;
    public const int VersusTicks = VersusSeconds * TicksPerSecond;

    public GameRound(GameMode mode, int seed)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        Mode = mode;
        Seed = seed;
        Main = new GameState(seed);
        if (mode == GameMode.Versus) Opponent = new GameState(seed);
    }

    public GameMode Mode { get; }
    public int Seed { get; }
    public GameState Main { get; }
    public GameState? Opponent { get; }
    public int Tick { get; private set; }
    public bool IsOver => Opponent is null ? Main.IsOver :
        Tick >= VersusTicks || (Main.IsOver && Opponent.IsOver);
    public MatchOutcome? Outcome => Opponent is null || !IsOver ? null :
        Main.Score > Opponent.Score ? MatchOutcome.PlayerWin :
        Main.Score < Opponent.Score ? MatchOutcome.AiWin : MatchOutcome.Draw;

    public bool TryApply(int board, GameAction action) => !IsOver && (board switch
    {
        0 => Main.TryApply(action),
        1 => Opponent?.TryApply(action) == true,
        _ => false
    });

    public void Step()
    {
        if (IsOver) return;
        Main.Advance(StepMs);
        Opponent?.Advance(StepMs);
        Tick++;
    }
}

public sealed class LiveRound
{
    private int AiIntervalTicks =>
Math.Max(2, 6 - ((Round.Opponent?.Level ?? Round.Main.Level) - 1) / 4);
    private readonly List<RecordedMove> _moves = [];
    private int _commandsThisTick;
    private bool _recordingFull;

    public LiveRound(GameMode mode, int seed) : this(new GameRound(mode, seed)) { }

    private LiveRound(GameRound round) => Round = round;

    public GameRound Round { get; }

    public static LiveRound Restore(ReplayClip clip)
    {
        // Replay actual moves, not fresh AI decisions, to recover both boards and their timers.
        var playback = new ReplayPlayback(clip);
        while (!playback.Finished) playback.Step();
        if (playback.Fault is { } fault) throw new InvalidDataException(fault);
        if (playback.Round.IsOver) throw new InvalidDataException("存档中的对局已结束。");

        var live = new LiveRound(playback.Round);
        live._moves.AddRange(clip.Moves);
        for (int i = clip.Moves.Length - 1; i >= 0 && clip.Moves[i].Tick == clip.EndTick; i--)
            live._commandsThisTick++;
        return live;
    }

    public bool ApplyHuman(GameAction action) => Round.Mode != GameMode.Spectate && Apply(0, action);

    public void Step()
    {
        if (Round.IsOver) return;
        Round.Step();
        _commandsThisTick = 0;
        if (Round.IsOver || Round.Tick % AiIntervalTicks != 0) return;
        var ai = Round.Mode == GameMode.Spectate ? Round.Main : Round.Opponent;
        if (ai is null || ai.IsOver) return;
        // Replan after gravity instead of replaying a path that might belong to an older pose/piece.
        var plan = AutoPlayer.FindPlan(ai);
        if (plan.Length != 0) Apply(Round.Mode == GameMode.Versus ? 1 : 0, plan[0]);
    }

    public ReplayClip Capture()
    {
        if (_recordingFull || Round.Tick > ReplayFile.MaxTicks)
            throw new InvalidDataException("本局超过单个录制文件的长度限制。");
        return new(ReplayFile.Version, Round.Seed, Round.Mode, Round.Tick, _moves.ToImmutableArray());
    }

    private bool Apply(int board, GameAction action)
    {
        if (_commandsThisTick >= ReplayFile.MaxMovesPerTick || !Round.TryApply(board, action)) return false;
        _commandsThisTick++;
        // A move at tick T occurs after the Tth gravity step and before the (T+1)th step.
        if (_moves.Count < ReplayFile.MaxMoves) _moves.Add(new(Round.Tick, board, action));
        else _recordingFull = true;
        return true;
    }
}
