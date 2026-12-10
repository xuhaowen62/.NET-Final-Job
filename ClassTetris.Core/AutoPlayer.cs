namespace ClassTetris.Core;

public static class AutoPlayer
{
    private static readonly GameAction[] Moves =
        [GameAction.Left, GameAction.Right, GameAction.Clockwise, GameAction.Counterclockwise, GameAction.Down];
    private readonly record struct Node(Piece Piece, int Parent, GameAction Move);

    public static GameAction[] FindPlan(GameState game)
    {
        if (game.IsPaused || game.IsOver) return [];

        // BFS: each state really is reachable through the same movement rules as a human player.
        var nodes = new List<Node> { new(game.Active, -1, default) };
        var visited = new HashSet<Piece> { game.Active };
        var landings = new HashSet<Piece>();
        int best = 0;
        double bestRating = double.NegativeInfinity;
        for (int i = 0; i < nodes.Count; i++)
        {
            var piece = nodes[i].Piece;
            var landing = game.ProjectDrop(piece);
            if (landings.Add(landing))
            {
                var trial = game.Copy();
                trial.LockAt(landing);
                double rating = Rate(trial, trial.Lines - game.Lines);
                if (rating > bestRating)
                {
                    best = i;
                    bestRating = rating;
                }
            }

            foreach (var move in Moves)
                if (game.TryAdvance(piece, move, out var next) && visited.Add(next))
                    nodes.Add(new Node(next, i, move));
        }

        var plan = new List<GameAction> { GameAction.HardDrop };
        for (int i = best; nodes[i].Parent >= 0; i = nodes[i].Parent)
            plan.Add(nodes[i].Move);
        plan.Reverse();
        return plan.ToArray();
    }

    // ponytail: look at one piece only. Penalize holes and uneven or tall stacks, reward cleared rows.
    private static double Rate(GameState board, int cleared)
    {
        if (board.IsOver) return -1_000_000;
        int holes = 0, heightSum = 0, maxHeight = 0, lastHeight = 0, roughness = 0;
        for (int x = 0; x < GameState.Columns; x++)
        {
            int height = 0;
            for (int y = 0; y < GameState.Rows; y++)
            {
                if (board[x, y] != Tetromino.Empty)
                {
                    if (height == 0) height = GameState.Rows - y;
                }
                else if (height != 0) holes++;
            }
            heightSum += height;
            maxHeight = Math.Max(maxHeight, height);
            if (x > 0) roughness += Math.Abs(height - lastHeight);
            lastHeight = height;
        }
        return 18 * cleared - 2 * heightSum - 8 * holes - 2 * roughness - 1.5 * maxHeight;
    }
}
