using ClassTetris.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ClassTetris.Tests;

[TestClass]
public sealed class GameStateBoundaryTests
{
    [TestMethod]
    public void SquarePieceRejectsRotationWithoutMoving()
    {
        var game = WithFirst(Tetromino.O);
        var before = game.Active;

        Assert.IsFalse(game.TryApply(GameAction.Clockwise));
        Assert.IsFalse(game.TryApply(GameAction.Counterclockwise));
        Assert.AreEqual(before, game.Active);
    }

    [TestMethod]
    public void ZeroAndNegativeFrameTimesDoNotAdvanceGravity()
    {
        var game = WithFirst(Tetromino.O);
        var before = game.Active;

        game.Advance(0);
        game.Advance(-100);

        Assert.AreEqual(before, game.Active);
    }

    [TestMethod]
    public void OneLongFrameIsCappedAtOneHundredMilliseconds()
    {
        var game = WithFirst(Tetromino.O);
        var startY = game.Active.Y;
        for (int i = 0; i < 7; i++) game.Advance(100);

        game.Advance(int.MaxValue);

        Assert.AreEqual(startY + 1, game.Active.Y);
    }

    [TestMethod]
    public void NonAdjacentCompletedRowsAreBothClearedAndScored()
    {
        var board = EmptyBoard();
        foreach (int y in new[] { GameState.Rows - 4, GameState.Rows - 1 })
            for (int x = 0; x < GameState.Columns; x++)
                if (x != 6) board[y, x] = Tetromino.Z;
        var game = WithFirst(Tetromino.I, board);

        Assert.IsTrue(game.TryApply(GameAction.Clockwise));
        Assert.IsTrue(game.TryApply(GameAction.HardDrop));

        Assert.AreEqual(2, game.Lines);
        Assert.AreEqual(200L, game.Score);
        Assert.AreEqual(2, Occupied(game));
        Assert.AreEqual(Tetromino.I, game[6, GameState.Rows - 1]);
        Assert.AreEqual(Tetromino.I, game[6, GameState.Rows - 2]);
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
