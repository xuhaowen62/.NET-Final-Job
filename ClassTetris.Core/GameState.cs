namespace ClassTetris.Core;

public sealed class GameState
{
    public const int Columns = 12;
    public const int Rows = 16;
    public const int LockDelayMs = 450;

    // ponytail: small deterministic wall/floor kicks; a transition-specific table is only needed for full SRS.
    private static readonly Cell[] Kicks =
        [new(0, 0), new(-1, 0), new(1, 0), new(-2, 0), new(2, 0), new(0, -1), new(-1, -1), new(1, -1), new(0, -2)];

    private Tetromino[,] _board;
    private Tetromino[] _bag = [Tetromino.I, Tetromino.J, Tetromino.L, Tetromino.O, Tetromino.S, Tetromino.T, Tetromino.Z];
    private int _bagIndex = 7;
    private uint _randomState;
    private int _gravityMs;
    private int _groundedMs;

    public GameState(int? seed = null, Tetromino[,]? initialBoard = null)
    {
        _board = new Tetromino[Rows, Columns];
        if (initialBoard is not null)
        {
            if (initialBoard.GetLength(0) != Rows || initialBoard.GetLength(1) != Columns)
                throw new ArgumentException($"棋盘数组必须是 [{Rows}, {Columns}]（行，列）。", nameof(initialBoard));
            foreach (var cell in initialBoard)
                if (cell > Tetromino.Z)
                    throw new ArgumentException("棋盘含未知的方块类型。", nameof(initialBoard));
            _board = (Tetromino[,])initialBoard.Clone();
        }

        _randomState = unchecked((uint)(seed ?? Random.Shared.Next()) + 0x9E3779B9u);
        if (_randomState == 0) _randomState = 1;
        Next = TakeFromBag();
        Spawn();
    }

    public Piece Active { get; private set; }
    public Piece Landing => ProjectDrop(Active);
    public Tetromino Next { get; private set; }
    public long Score { get; private set; }
    public int Lines { get; private set; }
    public int Level => 1 + Lines / 10;
    public int FallIntervalMs => Math.Max(75, 800 - 65 * Math.Min(Level - 1, 12));
    public int PiecesPlaced { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsOver { get; private set; }
    public Tetromino this[int column, int row] => _board[row, column];

    public GameState Copy()
    {
        // Value fields (including RNG and timers) are copied by MemberwiseClone; arrays must be detached.
        var copy = (GameState)MemberwiseClone();
        copy._board = (Tetromino[,])_board.Clone();
        copy._bag = (Tetromino[])_bag.Clone();
        return copy;
    }

    public void SetPaused(bool paused)
    {
        if (!IsOver) IsPaused = paused;
    }

    public bool TryApply(GameAction action)
    {
        if (IsPaused || IsOver) return false;
        if (action == GameAction.HardDrop)
        {
            LockAt(Landing);
            return true;
        }
        if (!TryAdvance(Active, action, out var next)) return false;
        Active = next;
        if (action == GameAction.Down) _gravityMs = 0;
        if (Fits(Active.Shift(0, 1))) _groundedMs = 0;
        return true;
    }

    public void Advance(int elapsedMs)
    {
        if (IsPaused || IsOver || elapsedMs <= 0) return;
        // Don't catch up a whole suspension, debugger break, or window drag in one frame.
        elapsedMs = Math.Min(100, elapsedMs);
        if (!Fits(Active.Shift(0, 1)))
        {
            _gravityMs = 0;
            _groundedMs += elapsedMs;
            if (_groundedMs >= LockDelayMs) LockAt(Active);
            return;
        }

        _groundedMs = 0;
        _gravityMs += elapsedMs;
        while (_gravityMs >= FallIntervalMs && Fits(Active.Shift(0, 1)))
        {
            Active = Active.Shift(0, 1);
            _gravityMs -= FallIntervalMs;
        }
    }

    private bool Fits(Piece piece)
    {
        foreach (var cell in piece.Cells)
        {
            int x = piece.X + cell.X, y = piece.Y + cell.Y;
            if ((uint)x >= Columns || (uint)y >= Rows || _board[y, x] != Tetromino.Empty)
                return false;
        }
        return true;
    }

    internal bool TryAdvance(Piece piece, GameAction action, out Piece result)
    {
        result = piece;
        if (action is GameAction.Clockwise or GameAction.Counterclockwise)
        {
            if (piece.Kind == Tetromino.O) return false;
            var rotated = piece with { Rotation = (piece.Rotation + (action == GameAction.Clockwise ? 1 : 3)) % 4 };
            foreach (var kick in Kicks)
            {
                var candidate = rotated.Shift(kick.X, kick.Y);
                if (Fits(candidate)) { result = candidate; return true; }
            }
            return false;
        }

        var moved = action switch
        {
            GameAction.Left => piece.Shift(-1, 0),
            GameAction.Right => piece.Shift(1, 0),
            GameAction.Down => piece.Shift(0, 1),
            _ => piece
        };
        if (moved == piece || !Fits(moved)) return false;
        result = moved;
        return true;
    }

    internal Piece ProjectDrop(Piece piece)
    {
        while (Fits(piece.Shift(0, 1))) piece = piece.Shift(0, 1);
        return piece;
    }

    internal void LockAt(Piece piece)
    {
        foreach (var cell in piece.Cells)
            _board[piece.Y + cell.Y, piece.X + cell.X] = piece.Kind;

        int cleared = ClearRows();
        Lines += cleared;
        Score += 100L * cleared;
        PiecesPlaced++;
        Spawn();
    }

    private int ClearRows()
    {
        int write = Rows - 1;
        for (int read = Rows - 1; read >= 0; read--)
        {
            int x = 0;
            while (x < Columns && _board[read, x] != Tetromino.Empty) x++;
            if (x == Columns) continue;
            if (write != read)
                for (x = 0; x < Columns; x++) _board[write, x] = _board[read, x];
            write--;
        }
        Array.Clear(_board, 0, (write + 1) * Columns);
        return write + 1;
    }

    private void Spawn()
    {
        Active = new Piece(Next, (Columns - 4) / 2, 0);
        Next = TakeFromBag();
        _gravityMs = _groundedMs = 0;
        IsOver = !Fits(Active);
    }

    private Tetromino TakeFromBag()
    {
        if (_bagIndex == _bag.Length)
        {
            for (int i = _bag.Length - 1; i > 0; i--)
            {
                // Xorshift32 keeps the seven-bag generator state small and explicitly copyable.
                _randomState ^= _randomState << 13;
                _randomState ^= _randomState >> 17;
                _randomState ^= _randomState << 5;
                int j = (int)(_randomState % (uint)(i + 1));
                (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
            }
            _bagIndex = 0;
        }
        return _bag[_bagIndex++];
    }
}
