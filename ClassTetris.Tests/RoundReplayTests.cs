using System.Text.Json;
using ClassTetris.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ClassTetris.Tests;

[TestClass]
public sealed class RoundReplayTests
{
    private string _directory = null!;
    private string ReplayPath => Path.Combine(_directory, $"game.{ReplayFile.Extension}");

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory("ClassTetris-replay-test-").FullName;

    [TestCleanup]
    public void CleanDirectory()
    {
        foreach (string file in Directory.EnumerateFiles(_directory)) File.Delete(file);
        Directory.Delete(_directory);
    }

    [TestMethod]
    public void VersusBoardsShareTheSamePieceOrderAcrossBagsWithoutSharingState()
    {
        var round = new GameRound(GameMode.Versus, 4321);
        var ai = round.Opponent!;
        Assert.AreNotSame(round.Main, ai);
        for (int piece = 0; piece < 10; piece++)
        {
            AssertSameBoard(round.Main, ai);
            var untouched = ai.Copy();
            int offset = (piece % 3 - 1) * 4;
            var move = offset < 0 ? GameAction.Left : GameAction.Right;
            for (int i = 0; i < Math.Abs(offset); i++) Assert.IsTrue(round.TryApply(0, move));
            Assert.IsTrue(round.TryApply(0, GameAction.HardDrop));
            AssertSameBoard(untouched, ai);
            for (int i = 0; i < Math.Abs(offset); i++) Assert.IsTrue(round.TryApply(1, move));
            Assert.IsTrue(round.TryApply(1, GameAction.HardDrop));
        }
        AssertSameBoard(round.Main, ai);
    }

    [TestMethod]
    public void ToppingOutOnlyStopsThatBoardAndEqualScoresAreADraw()
    {
        var round = new GameRound(GameMode.Versus, 123);
        for (int i = 0; i < GameState.Rows && !round.Main.IsOver; i++)
            Assert.IsTrue(round.TryApply(0, GameAction.HardDrop));
        Assert.IsTrue(round.Main.IsOver);
        Assert.IsFalse(round.IsOver);
        Assert.IsFalse(round.TryApply(0, GameAction.Left));
        Assert.IsNull(round.Outcome);
        round.Step();
        Assert.AreEqual(1, round.Tick);

        for (int i = 0; i < GameState.Rows && !round.IsOver; i++)
            Assert.IsTrue(round.TryApply(1, GameAction.HardDrop));
        Assert.IsTrue(round.IsOver);
        Assert.AreEqual(MatchOutcome.Draw, round.Outcome);
        round.Step();
        Assert.AreEqual(1, round.Tick);
    }

    [TestMethod]
    public void SoloRoundTripPreservesOrderedMovesAtTickZeroAndAtTheLastTick()
    {
        int seed = Enumerable.Range(1, 100).First(s => new GameState(s).Active.Kind == Tetromino.T);
        var live = new LiveRound(GameMode.Solo, seed);
        Assert.IsTrue(live.ApplyHuman(GameAction.Left));
        Assert.IsTrue(live.ApplyHuman(GameAction.Clockwise));
        Assert.IsTrue(live.ApplyHuman(GameAction.Down));
        var initial = live.Round.Main.Copy();
        var zeroLengthClip = live.Capture();
        var instant = new ReplayPlayback(zeroLengthClip);
        Assert.IsTrue(instant.Finished);
        AssertSameBoard(initial, instant.Round.Main);

        for (int i = 0; i < 81; i++) live.Step();
        Assert.IsTrue(live.ApplyHuman(GameAction.HardDrop));
        Assert.IsTrue(live.ApplyHuman(GameAction.Right));
        Assert.AreEqual(3, zeroLengthClip.Moves.Length);

        ReplayFile.Save(ReplayPath, live.Capture());
        var loaded = ReplayFile.Load(ReplayPath);
        Assert.AreEqual(seed, loaded.Seed);
        Assert.AreEqual(live.Round.Tick, loaded.Moves[^1].Tick);
        var playback = new ReplayPlayback(loaded);
        AssertSameBoard(initial, playback.Round.Main);
        PlayToEnd(live.Round, playback);
        playback.Restart();
        Assert.AreEqual(0, playback.Round.Tick);
        AssertSameBoard(initial, playback.Round.Main);
        PlayToEnd(live.Round, playback);
    }

    [TestMethod]
    public void VersusReplaysBothSidesAndStopsAtTheTimeLimit()
    {
        var live = new LiveRound(GameMode.Versus, 9182);
        Assert.IsTrue(live.ApplyHuman(GameAction.Left));
        for (int i = 0; i < GameRound.VersusTicks && !live.Round.IsOver; i++) live.Step();

        Assert.IsTrue(live.Round.IsOver);
        Assert.AreEqual(GameRound.VersusTicks, live.Round.Tick);
        Assert.IsTrue(live.Round.Opponent!.Lines > 0);
        Assert.AreEqual(MatchOutcome.AiWin, live.Round.Outcome);
        Assert.IsFalse(live.ApplyHuman(GameAction.HardDrop));
        live.Step();
        Assert.AreEqual(GameRound.VersusTicks, live.Round.Tick);

        var clip = live.Capture();
        Assert.IsTrue(clip.Moves.Any(move => move.Board == 0));
        Assert.IsTrue(clip.Moves.Any(move => move.Board == 1));
        ReplayFile.Save(ReplayPath, clip);
        PlayToEnd(live.Round, new ReplayPlayback(ReplayFile.Load(ReplayPath)));
    }

    [TestMethod]
    public void SpectateRejectsHumanMovesButRecordsAndReplaysAiMoves()
    {
        var live = new LiveRound(GameMode.Spectate, 7);
        Assert.IsNull(live.Round.Opponent);
        Assert.IsFalse(live.ApplyHuman(GameAction.HardDrop));
        for (int i = 0; i < 400; i++) live.Step();
        Assert.IsTrue(live.Round.Main.PiecesPlaced > 0);
        var clip = live.Capture();
        Assert.IsTrue(clip.Moves.All(move => move.Board == 0));
        PlayToEnd(live.Round, new ReplayPlayback(clip));
    }

    [DataTestMethod]
    [DataRow("{broken")]
    [DataRow("""{"version":1,"mode":"solo","endTick":0,"moves":[]}""")]
    [DataRow("""{"version":1,"seed":7,"mode":"alien","endTick":0,"moves":[]}""")]
    [DataRow("""{"version":1,"seed":7,"mode":"solo","endTick":0,"moves":[{"tick":0,"action":"left"}]}""")]
    [DataRow("""{"version":1,"seed":7,"seed":3,"mode":"solo","endTick":0,"moves":[]}""")]
    public void BrokenJsonAndMissingOrAmbiguousFieldsAreRejected(string contents)
    {
        File.WriteAllText(ReplayPath, contents);
        Assert.ThrowsException<JsonException>(() => ReplayFile.Load(ReplayPath));
    }

    [DataTestMethod]
    [DataRow("""{"version":2,"seed":7,"mode":"solo","endTick":0,"moves":[]}""")]
    [DataRow("""{"version":1,"seed":7,"mode":"versus","endTick":4501,"moves":[]}""")]
    [DataRow("""{"version":1,"seed":7,"mode":"solo","endTick":0,"moves":[{"tick":1,"board":0,"action":"left"}]}""")]
    [DataRow("""{"version":1,"seed":7,"mode":"solo","endTick":1,"moves":[{"tick":1,"board":1,"action":"left"}]}""")]
    [DataRow("""{"version":1,"seed":7,"mode":"solo","endTick":3,"moves":[{"tick":2,"board":0,"action":"left"},{"tick":1,"board":0,"action":"right"}]}""")]
    public void InconsistentReplayMetadataIsRejected(string contents)
    {
        File.WriteAllText(ReplayPath, contents);
        Assert.ThrowsException<InvalidDataException>(() => ReplayFile.Load(ReplayPath));
    }

    [TestMethod]
    public void IllegalRecordedMoveStopsPlaybackInsteadOfHanging()
    {
        var clip = new ReplayClip(ReplayFile.Version, 7, GameMode.Solo, 2,
            [.. Enumerable.Repeat(new RecordedMove(1, 0, GameAction.Left), GameState.Columns)]);
        var playback = new ReplayPlayback(clip);
        Assert.IsFalse(playback.Finished);
        playback.Step();
        Assert.IsTrue(playback.Finished);
        Assert.IsNotNull(playback.Fault);
        playback.Step();
        Assert.AreEqual(1, playback.Round.Tick);
        playback.Restart();
        Assert.IsNull(playback.Fault);
        Assert.AreEqual(0, playback.Round.Tick);
        Assert.ThrowsException<InvalidDataException>(() => LiveRound.Restore(clip));
    }

    [TestMethod]
    public void FailedReplacementOfAnOccupiedRecordingPreservesTheOriginal()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows sharing semantics only.");
        var clip = new LiveRound(GameMode.Solo, 7).Capture();
        ReplayFile.Save(ReplayPath, clip);
        using (File.Open(ReplayPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsException<IOException>(() => ReplayFile.Load(ReplayPath));
            try
            {
                ReplayFile.Save(ReplayPath, clip with { Seed = 8 });
                Assert.Fail("录像文件被占用时不应覆盖成功。");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Assert.AreEqual(7, ReplayFile.Load(ReplayPath).Seed);
        Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
    }

    [DataTestMethod]
    [DataRow(GameMode.Solo)]
    [DataRow(GameMode.Versus)]
    [DataRow(GameMode.Spectate)]
    public void AutosaveRestoresTheRoundAndAppendsNewMovesWithoutLosingHistory(GameMode mode)
    {
        var original = new LiveRound(mode, 9182);
        if (mode != GameMode.Spectate)
        {
            Assert.IsTrue(original.ApplyHuman(GameAction.Left));
            Assert.IsTrue(original.ApplyHuman(GameAction.HardDrop));
        }
        for (int i = 0; i < 197; i++) original.Step();
        if (mode != GameMode.Spectate) Assert.IsTrue(original.ApplyHuman(GameAction.Right));

        var store = new ProgressStore(_directory);
        Assert.IsNull(store.Save(original));
        var (restored, notice) = new ProgressStore(_directory).Load();
        Assert.IsNull(notice);
        Assert.IsNotNull(restored);
        AssertSameRound(original.Round, restored.Round);
        CollectionAssert.AreEqual(original.Capture().Moves.ToArray(), restored.Capture().Moves.ToArray());

        if (mode != GameMode.Spectate)
        {
            Assert.IsTrue(original.ApplyHuman(GameAction.HardDrop));
            Assert.IsTrue(restored.ApplyHuman(GameAction.HardDrop));
        }
        for (int i = 0; i < 61; i++)
        {
            original.Step();
            restored.Step();
            AssertSameRound(original.Round, restored.Round);
        }
        CollectionAssert.AreEqual(original.Capture().Moves.ToArray(), restored.Capture().Moves.ToArray());
        PlayToEnd(restored.Round, new ReplayPlayback(restored.Capture()));
        Assert.IsNull(store.Clear());
        Assert.AreEqual((null, null), store.Load());
    }

    [TestMethod]
    public void RestoringAtTickZeroRetainsThatTicksInputLimit()
    {
        var original = new LiveRound(GameMode.Solo, 7);
        for (int i = 0; i < 128; i++)
            Assert.IsTrue(original.ApplyHuman(i % 2 == 0 ? GameAction.Left : GameAction.Right));

        var restored = LiveRound.Restore(original.Capture());
        Assert.IsFalse(restored.ApplyHuman(GameAction.Left));
        restored.Step();
        Assert.IsTrue(restored.ApplyHuman(GameAction.Left));
        PlayToEnd(restored.Round, new ReplayPlayback(restored.Capture()));
    }

    [TestMethod]
    public void BrokenAutosaveIsIgnoredAndCanBeReplaced()
    {
        var store = new ProgressStore(_directory);
        Assert.AreEqual((null, null), store.Load());
        File.WriteAllText(Path.Combine(_directory, ProgressStore.FileName), "{broken");
        var (round, notice) = store.Load();
        Assert.IsNull(round);
        Assert.IsNotNull(notice);
        Assert.IsNull(store.Save(new LiveRound(GameMode.Solo, 7)));
        Assert.AreEqual(7, store.Load().Round?.Round.Seed);
    }

    [TestMethod]
    public void FinishedGameCannotBeSavedOrResumed()
    {
        var store = new ProgressStore(_directory);
        var live = new LiveRound(GameMode.Solo, 7);
        while (!live.Round.IsOver) Assert.IsTrue(live.ApplyHuman(GameAction.HardDrop));
        Assert.IsNotNull(store.Save(live));
        Assert.AreEqual((null, null), store.Load());

        ReplayFile.Save(Path.Combine(_directory, ProgressStore.FileName), live.Capture());
        var (round, notice) = store.Load();
        Assert.IsNull(round);
        Assert.IsNotNull(notice);
    }

    [TestMethod]
    public void OccupiedAutosaveReportsFailureWithoutLosingTheOldRound()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows sharing semantics only.");
        var store = new ProgressStore(_directory);
        Assert.IsNull(store.Save(new LiveRound(GameMode.Solo, 7)));
        using (File.Open(Path.Combine(_directory, ProgressStore.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.IsNotNull(store.Load().Notice);
            Assert.IsNotNull(store.Save(new LiveRound(GameMode.Solo, 8)));
            Assert.IsNotNull(store.Clear());
        }
        Assert.AreEqual(7, store.Load().Round?.Round.Seed);
        Assert.AreEqual(1, Directory.GetFiles(_directory).Length);
    }

    private static void PlayToEnd(GameRound expected, ReplayPlayback playback)
    {
        for (int i = 0; i <= expected.Tick && !playback.Finished; i++) playback.Step();
        Assert.IsTrue(playback.Finished);
        Assert.IsNull(playback.Fault);
        AssertSameRound(expected, playback.Round);
    }

    private static void AssertSameRound(GameRound expected, GameRound actual)
    {
        Assert.AreEqual(expected.Tick, actual.Tick);
        Assert.AreEqual(expected.Mode, actual.Mode);
        Assert.AreEqual(expected.Outcome, actual.Outcome);
        AssertSameBoard(expected.Main, actual.Main);
        if (expected.Opponent is { } ai) AssertSameBoard(ai, actual.Opponent!);
    }

    private static void AssertSameBoard(GameState expected, GameState actual)
    {
        Assert.AreEqual(expected.Active, actual.Active);
        Assert.AreEqual(expected.Next, actual.Next);
        Assert.AreEqual(expected.PiecesPlaced, actual.PiecesPlaced);
        Assert.AreEqual(expected.Lines, actual.Lines);
        Assert.AreEqual(expected.Score, actual.Score);
        Assert.AreEqual(expected.Level, actual.Level);
        Assert.AreEqual(expected.IsOver, actual.IsOver);
        for (int y = 0; y < GameState.Rows; y++)
            for (int x = 0; x < GameState.Columns; x++)
                Assert.AreEqual(expected[x, y], actual[x, y], $"棋盘格 ({x}, {y})");
    }
}
