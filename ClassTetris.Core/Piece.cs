namespace ClassTetris.Core;

public enum Tetromino : byte { Empty, I, J, L, O, S, T, Z }
public enum GameAction { Left, Right, Down, Clockwise, Counterclockwise, HardDrop }
public readonly record struct Cell(int X, int Y);

public readonly record struct Piece(Tetromino Kind, int X, int Y, int Rotation = 0)
{
    private static readonly Cell[][][] Shapes = BuildShapes();

    public ReadOnlySpan<Cell> Cells => Shapes[(int)Kind][Rotation];

    internal Piece Shift(int x, int y) => this with { X = X + x, Y = Y + y };

    private static Cell[][][] BuildShapes()
    {
        Cell[][] initial =
        [
            [],
            [new(0, 1), new(1, 1), new(2, 1), new(3, 1)], // I
            [new(0, 0), new(0, 1), new(1, 1), new(2, 1)], // J
            [new(2, 0), new(0, 1), new(1, 1), new(2, 1)], // L
            [new(1, 0), new(2, 0), new(1, 1), new(2, 1)], // O
            [new(1, 0), new(2, 0), new(0, 1), new(1, 1)], // S
            [new(1, 0), new(0, 1), new(1, 1), new(2, 1)], // T
            [new(0, 0), new(1, 0), new(1, 1), new(2, 1)]  // Z
        ];

        var shapes = new Cell[initial.Length][][];
        for (int kind = 0; kind < initial.Length; kind++)
        {
            var rotations = shapes[kind] = new Cell[4][];
            rotations[0] = initial[kind];
            int pivotWidth = kind == (int)Tetromino.I ? 4 : 3;
            for (int r = 1; r < 4; r++)
                rotations[r] = kind == (int)Tetromino.O ? rotations[0] :
                    Array.ConvertAll(rotations[r - 1], cell => new Cell(pivotWidth - 1 - cell.Y, cell.X));
        }
        return shapes;
    }
}
