using ClassTetris.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ClassTetris.Tests;

[TestClass]
public sealed class GameStateTests
{
    [TestMethod]
    public void WallsAndStackRejectMovesWithoutChangingThePiece()
    {
        var board = EmptyBoard();
        board[2, 5] = Tetromino.T;
        var game = WithFirst(Tetromino.O, board);
        Assert.IsFalse(game.TryApply(GameAction.Down));
        Assert.AreEqual(game.Active, game.Landing);
        while (game.TryApply(GameAction.Left)) { }
        var atWall = game.Active;
        Assert.IsFalse(game.TryApply(GameAction.Left));
        Assert.AreEqual(0, atWall.X + atWall.Cells[0].X);
        Assert.AreEqual(atWall, game.Active);
        Assert.IsFalse(game.TryApply((GameAction)999));
    }

    [TestMethod]
    public void FourRotationsReturnToStartAndCounterclockwiseUndoesClockwise()
    {
        var game = WithFirst(Tetromino.T);
        var initial = game.Active;
        Assert.IsTrue(game.TryApply(GameAction.Clockwise));
        Assert.AreEqual(1, game.Active.Rotation);
        Assert.IsTrue(game.TryApply(GameAction.Counterclockwise));
        Assert.AreEqual(initial, game.Active);
        for (int i = 0; i < 4; i++) Assert.IsTrue(game.TryApply(GameAction.Clockwise));
        Assert.AreEqual(initial, game.Active);
    }

    [TestMethod]
    public void LongPieceCanRotateAtTheWallUsingAnOffset()
    {
        var game = WithFirst(Tetromino.I);
        Assert.IsTrue(game.TryApply(GameAction.Clockwise));
        while (game.TryApply(GameAction.Left)) { }
        Assert.AreEqual(-2, game.Active.X);
        Assert.IsTrue(game.TryApply(GameAction.Counterclockwise));
        Assert.AreEqual(0, game.Active.X);
        Assert.AreEqual(0, game.Active.Rotation);
    }

    [TestMethod]
    public void RotationCannotOverwriteOccupiedCells()
    {
        var board = EmptyBoard();
        for (int y = 0; y <= 3; y++)
            for (int x = 0; x < GameState.Columns; x++) board[y, x] = Tetromino.Z;
        board[0, 5] = board[1, 4] = board[1, 5] = board[1, 6] = Tetromino.Empty;
        var game = WithFirst(Tetromino.T, board);
        var before = game.Active;
        Assert.IsFalse(game.IsOver);
        Assert.IsFalse(game.TryApply(GameAction.Clockwise));
        Assert.IsFalse(game.TryApply(GameAction.Counterclockwise));
        Assert.AreEqual(before, game.Active);
    }

    [TestMethod]
    public void SingleClearScores100AndMovesRowsDown()
    {
        var board = EmptyBoard();
        for (int x = 0; x < GameState.Columns; x++)
            if (x is not (5 or 6)) board[GameState.Rows - 1, x] = Tetromino.Z;
        board[GameState.Rows - 3, 0] = Tetromino.J;
        var game = WithFirst(Tetromino.O, board);
        Assert.IsTrue(game.TryApply(GameAction.HardDrop));
        Assert.AreEqual(1, game.Lines);
        Assert.AreEqual(100L, game.Score);
        Assert.AreEqual(Tetromino.J, game[0, GameState.Rows - 2]);
        Assert.AreEqual(Tetromino.Empty, game[0, GameState.Rows - 3]);
        Assert.AreEqual(Tetromino.O, game[5, GameState.Rows - 1]);
        Assert.AreEqual(Tetromino.Empty, game[4, GameState.Rows - 1]);
    }

    [TestMethod]
    public void FourLineClearAdds400AndLeavesOnlyTheSurvivingRow()
    {
        var board = EmptyBoard();
        for (int y = GameState.Rows - 4; y < GameState.Rows; y++)
            for (int x = 0; x < GameState.Columns; x++)
                if (x != 6) board[y, x] = Tetromino.S;
        board[GameState.Rows - 5, 0] = Tetromino.L;
        var game = WithFirst(Tetromino.I, board);
        Assert.IsTrue(game.TryApply(GameAction.Clockwise));
        Assert.IsTrue(game.TryApply(GameAction.HardDrop));
        Assert.AreEqual(4, game.Lines);
        Assert.AreEqual(400L, game.Score);
        Assert.AreEqual(1, Occupied(game));
        Assert.AreEqual(Tetromino.L, game[0, GameState.Rows - 1]);
    }

    [TestMethod]
    public void DropUsesPreviewAndAwardsNoPointsWithoutClearingRows()
    {
        var game = WithFirst(Tetromino.O);
        var ghost = game.Landing;
        var preview = game.Next;
        Assert.IsTrue(game.TryApply(GameAction.HardDrop));
        Assert.AreEqual(preview, game.Active.Kind);
        Assert.AreEqual(0L, game.Score);
        Assert.AreEqual(4, Occupied(game));
        foreach (var cell in ghost.Cells)
            Assert.AreEqual(ghost.Kind, game[ghost.X + cell.X, ghost.Y + cell.Y]);
    }

    [TestMethod]
    public void PauseFreezesTimeAndInputsAndGravityContinuesAfterResume()
    {
        var game = WithFirst(Tetromino.O);
        var start = game.Active;
        for (int i = 0; i < 7; i++) game.Advance(100);
        game.SetPaused(true);
        Assert.IsFalse(game.TryApply(GameAction.HardDrop));
        for (int i = 0; i < 20; i++) game.Advance(100);
        Assert.AreEqual(start, game.Active);
        game.SetPaused(false);
        game.Advance(99);
        Assert.AreEqual(start, game.Active);
        game.Advance(1);
        Assert.AreEqual(start.Y + 1, game.Active.Y);
    }

    [TestMethod]
    public void SoftDropStopsAtTheFloorBeforeTheLockDelayExpires()
    {
        var game = WithFirst(Tetromino.O);
        while (game.TryApply(GameAction.Down)) { }
        Assert.AreEqual(0, Occupied(game));
        for (int i = 0; i < 4; i++) game.Advance(100);
        game.Advance(49);
        Assert.AreEqual(0, game.PiecesPlaced);
        game.Advance(1);
        Assert.AreEqual(1, game.PiecesPlaced);
        Assert.AreEqual(4, Occupied(game));
    }

    [TestMethod]
    public void SpawningIntoTheStackEndsTheRound()
    {
        var game = WithFirst(Tetromino.O);
        for (int i = 0; i < GameState.Rows && !game.IsOver; i++)
            Assert.IsTrue(game.TryApply(GameAction.HardDrop));
        Assert.IsTrue(game.IsOver);
        Assert.IsFalse(game.TryApply(GameAction.Right));
        Assert.IsFalse(game.TryApply(GameAction.HardDrop));
        var before = game.PiecesPlaced;
        game.Advance(100);
        Assert.AreEqual(before, game.PiecesPlaced);
    }

    [TestMethod]
    public void CopyDetachesTheBoardAndKeepsTheSameFutureBag()
    {
        var board = EmptyBoard();
        var original = WithFirst(Tetromino.O, board);
        board[GameState.Rows - 1, 0] = Tetromino.J;
        var copy = original.Copy();
        Assert.AreEqual(Tetromino.Empty, original[0, GameState.Rows - 1]);
        var cycle = original.Copy();
        var kinds = new HashSet<Tetromino>();
        for (int i = 0; i < 10; i++)
        {
            Assert.AreEqual(cycle.Active, copy.Active);
            Assert.AreEqual(cycle.Next, copy.Next);
            if (i < 7) Assert.IsTrue(kinds.Add(copy.Active.Kind));
            foreach (var move in AutoPlayer.FindPlan(copy))
            {
                Assert.IsTrue(copy.TryApply(move));
                Assert.IsTrue(cycle.TryApply(move));
            }
        }
        Assert.AreEqual(10, copy.PiecesPlaced);
        Assert.AreEqual(0, original.PiecesPlaced);
        Assert.AreEqual(0, Occupied(original));
    }

    [TestMethod]
    public void InvalidInitialBoardIsRejected()
    {
        Assert.ThrowsException<ArgumentException>(() => new GameState(initialBoard: new Tetromino[12, 16]));
        var board = EmptyBoard();
        board[0, 0] = (Tetromino)255;
        Assert.ThrowsException<ArgumentException>(() => new GameState(initialBoard: board));
    }

    [TestMethod]
    public void AiFindsLegalPathsAndLevelsUpWithoutChangingTheSearchInput()
    {
        var game = new GameState(seed: 73);
        int initialInterval = game.FallIntervalMs;
        for (int i = 0; i < 80 && !game.IsOver; i++)
        {
            var before = (game.Active, game.Next, game.PiecesPlaced, game.Score);
            var plan = AutoPlayer.FindPlan(game);
            Assert.AreEqual(before, (game.Active, game.Next, game.PiecesPlaced, game.Score));
            Assert.AreEqual(GameAction.HardDrop, plan[^1]);
            foreach (var move in plan) Assert.IsTrue(game.TryApply(move));
        }
        Assert.IsTrue(game.Lines >= 10);
        Assert.AreEqual((long)game.Lines * 100, game.Score);
        Assert.IsTrue(game.FallIntervalMs < initialInterval);
        Assert.AreEqual(1 + game.Lines / 10, game.Level);
    }

    private static Tetromino[,] EmptyBoard() => new Tetromino[GameState.Rows, GameState.Columns];

    private static GameState WithFirst(Tetromino kind, Tetromino[,]? board = null)
    {
        for (int seed = 0; seed < 1000; seed++)
        {
            var game = new GameState(seed, board);
            if (game.Active.Kind == kind) return game;
        }
        throw new InvalidOperationException($"No test seed starts with {kind}.");
    }

    private static int Occupied(GameState game)
    {
        int count = 0;
        for (int y = 0; y < GameState.Rows; y++)
            for (int x = 0; x < GameState.Columns; x++)
                if (game[x, y] != Tetromino.Empty) count++;
        return count;
    }
}
