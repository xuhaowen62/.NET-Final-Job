using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using ClassTetris.Core;

namespace ClassTetris.App;

internal sealed class GamePainter : IDisposable
{
    public const int Width = 1040;
    public const int Height = 720;
    private const int Tile = 28;
    private const int ToolbarY = 88, FooterY = 646;
    private static readonly Color Backdrop = C(0x0B111A);
    private static readonly Color Panel = C(0x141F2D);
    private static readonly Color Stroke = C(0x2A394E);
    private static readonly Color Light = C(0xECF3FA);
    private static readonly Color Muted = C(0xA7B8CC);
    private static readonly Color Mint = C(0x75E8CD);
    private static readonly Color Amber = C(0xFFD285);
    private static readonly Color Violet = C(0xC5ABFF);
    private static readonly Color[] Palette =
        [Color.Transparent, C(0x58DCEB), C(0x7098FB), C(0xFFAA64), C(0xF5D467), C(0x73DB91), C(0xC697FF), C(0xFA7D97)];
    private static readonly (string Key, string Action)[] PlayerControls =
    [
        ("← / →", "左右移动"), ("↓", "加速下落"), ("↑ / X", "顺时针旋转"),
        ("Z", "逆时针旋转"), ("Space", "直接落底"), ("P / Esc", "暂停 / 继续")
    ];
    private static readonly (string Key, string Action)[] SpectateControls =
        [("Enter", "开始观战"), ("P / Esc", "暂停 / 继续"), ("R", "重新开局"), ("F5", "保存录像"), ("F6", "打开回放")];
    private static readonly (string Key, string Action)[] ReplayControls =
        [("Enter", "继续播放"), ("P / Esc", "暂停 / 继续"), ("R", "从头播放"), ("F8", "切换倍速"), ("F7", "退出回放")];

    private readonly Font _title = new("Microsoft YaHei UI", 36, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _heading = new("Microsoft YaHei UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _body = new("Microsoft YaHei UI", 15, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _small = new("Microsoft YaHei UI", 13, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _overlay = new("Microsoft YaHei UI", 27, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _digit = new("Consolas", 34, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _number = new("Consolas", 23, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _compact = new("Consolas", 18, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _tiny = new("Consolas", 13, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly StringFormat _left = new()
        { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
    private readonly StringFormat _center = new()
        { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

    private readonly record struct ButtonSpec(RectangleF Bounds, Command Command, string Label, string Key,
        bool Selected = false, bool Enabled = true);

    private static (float Scale, float X, float Y) Layout(Size size)
    {
        float scale = Math.Min(size.Width / (float)Width, size.Height / (float)Height);
        return (scale, (size.Width - Width * scale) / 2, (size.Height - Height * scale) / 2);
    }

    public static Command HitTest(Size surface, Point location, ScreenState view)
    {
        var (scale, x, y) = Layout(surface);
        if (scale <= 0 || view.Busy) return Command.None;
        var point = new PointF((location.X - x) / scale, (location.Y - y) / scale);
        foreach (var button in Buttons(view))
            if (button.Enabled && button.Bounds.Contains(point)) return button.Command;
        return Command.None;
    }

    public void Paint(Graphics g, Size surface, ScreenState view, long highScore, string? scoreNotice,
        string? fileNotice, bool fileWarning, Command hover)
    {
        g.Clear(Backdrop);
        var (scale, x, y) = Layout(surface);
        if (scale <= 0) return;
        var original = g.Save();
        try
        {
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var area = new Rectangle(0, 0, Width, Height);
            using (var gradient = new LinearGradientBrush(area, C(0x132432), Backdrop, 81f))
                g.FillRectangle(gradient, area);

            Text(g, "俄罗斯方块", _title, Light, new(28, 16, 260, 60));
            var (label, color) = Status(view);
            Pill(g, new(294, 24, 502, 44), label, color);
            var bestCard = new RectangleF(818, 24, 190, 44);
            Round(g, bestCard, Panel, Stroke);
            DrawHex(g, highScore, bestCard, Amber);

            if (view.Round.Opponent is { } opponent)
            {
                DrawSide(g, view, view.Round.Main, 42, new(408, 156, 104, 468), ai: false, secondary: false);
                DrawSide(g, view, opponent, 538, new(904, 156, 104, 468), ai: true, secondary: true);
            }
            else
            {
                DrawInstructions(g, view);
                DrawSide(g, view, view.Round.Main, 352, new(738, 156, 270, 468),
                    ai: view.Round.Mode == GameMode.Spectate, secondary: false);
            }

            foreach (var button in Buttons(view)) DrawButton(g, button, !view.Busy, hover);
            DrawFooter(g, view);
            if (scoreNotice is not null) Text(g, scoreNotice, _small, Amber, new(32, 692, 460, 20));
            string? replayNotice = fileNotice ?? view.Replay?.Fault;
            if (replayNotice is not null)
            {
                var noticeArea = scoreNotice is null ? new RectangleF(32, 692, 976, 20) : new(520, 692, 488, 20);
                Text(g, replayNotice, _small, fileWarning || fileNotice is null ? Amber : Mint, noticeArea);
            }
        }
        finally { g.Restore(original); }
    }

    private static string ModeName(GameMode mode) => mode switch
    {
        GameMode.Versus => "人机对战",
        GameMode.Spectate => "AI 观战",
        _ => "单人游戏"
    };

    private static string OutcomeName(MatchOutcome outcome) => outcome switch
    {
        MatchOutcome.PlayerWin => "玩家获胜",
        MatchOutcome.AiWin => "AI 获胜",
        _ => "平局"
    };

    private static (string Label, Color Ink) Status(ScreenState view)
    {
        var (phase, ink) = view.Stage switch
        {
            RoundStage.Ready => ("等待开始", Muted),
            RoundStage.Paused => ("已暂停", Amber),
            RoundStage.Finished => (view.Replay is null ? "游戏结束" : view.Replay.Fault is null ? "回放结束" : "回放中断", Amber),
            _ => (view.Replay is not null ? "播放中" : "进行中", Mint)
        };
        string label = (view.Replay is null ? "" : "回放  ·  ") + ModeName(view.Round.Mode) + "  ·  " + phase;
        if (view.Round.Outcome is { } outcome)
            label += "  ·  " + OutcomeName(outcome);
        else if (view.Round.Mode == GameMode.Versus)
            label += "  ·  剩余 " + TimeText(GameRound.VersusTicks - view.Round.Tick + GameRound.TicksPerSecond - 1);
        return (label, ink);
    }

    private static IEnumerable<ButtonSpec> Buttons(ScreenState view)
    {
        bool replay = view.Replay is not null;
        if (!replay)
        {
            yield return new(new(32, ToolbarY, 122, 42), Command.Solo, "单人", "F1", view.Round.Mode == GameMode.Solo);
            yield return new(new(164, ToolbarY, 151, 42), Command.Versus, "人机对战", "F2", view.Round.Mode == GameMode.Versus);
            yield return new(new(325, ToolbarY, 142, 42), Command.Spectate, "AI 观战", "F3", view.Round.Mode == GameMode.Spectate);
            if (view.Stage is (RoundStage.Ready or RoundStage.Paused))
                yield return new(new(490, ToolbarY, 170, 42), Command.GameSpeed,
                    $"倍速 {view.GameSpeed:0.#}×", "F9");
        }
        var (label, key) = view.Stage switch
        {
            RoundStage.Ready => ("开始游戏", "Enter"),
            RoundStage.Paused => (replay ? "继续播放" : "继续游戏", "Enter"),
            RoundStage.Finished => (replay ? "再播一遍" : "再玩一局", "Enter"),
            _ => (replay ? "暂停播放" : "暂停游戏", "P")
        };
        yield return new(new(674, ToolbarY, 184, 42), Command.Primary, label, key);
        yield return new(new(868, ToolbarY, 140, 42), Command.Restart, replay ? "从头播放" : "重新开始", "R");
        yield return replay
            ? new(new(32, FooterY, 166, 39), Command.ExitReplay, "退出回放", "F7")
            : new(new(32, FooterY, 166, 39), Command.SaveReplay, "保存录像", "F5", Enabled: view.Stage != RoundStage.Ready);
        yield return new(new(208, FooterY, 166, 39), Command.OpenReplay, "打开回放", "F6");
        if (replay)
            yield return new(new(852, FooterY, 156, 39), Command.Speed,
                $"倍速 {view.Rate.ToString("0.#", CultureInfo.InvariantCulture)}×", "F8", Selected: true);
    }

    private void DrawButton(Graphics g, ButtonSpec button, bool interactive, Command hover)
    {
        var r = button.Bounds;
        bool enabled = interactive && button.Enabled;
        bool primary = enabled && button.Command == Command.Primary;
        bool hot = enabled && hover == button.Command;
        Color fill = !enabled ? Panel : primary ? hot ? C(0xA1F7E2) : Mint :
            button.Selected ? hot ? C(0x594778) : C(0x393052) : hot ? C(0x304460) : C(0x213149);
        Color ink = !enabled ? C(0x8193A8) : primary ? Backdrop : button.Selected ? Violet : Light;
        Round(g, r, fill, primary ? null : Stroke, 8);
        Text(g, button.Label, _body, ink, new(r.X + 13, r.Y, r.Width - 62, r.Height));
        Center(g, button.Key, _small, ink, new(r.Right - 48, r.Y, 45, r.Height));
    }

    private void DrawFooter(Graphics g, ScreenState view)
    {
        int tick = view.Round.Tick;
        if (view.Replay is { } replay)
        {
            Text(g, "播放录像 · 不计入最高分", _body, Violet, new(40, ToolbarY, 600, 42));
            var track = new RectangleF(413, 674, 410, 5);
            Round(g, track, Stroke, radius: 2.5f);
            float fraction = replay.EndTick == 0 ? 1 : tick / (float)replay.EndTick;
            if (fraction > 0) Fill(g, track with { Width = track.Width * fraction }, Violet);
            Center(g, $"{TimeText(tick, tenths: true)} / {TimeText(replay.EndTick, tenths: true)}",
                _compact, Light, new(392, FooterY, 452, 25));
        }
        else
        {
            if (view.Round.Mode == GameMode.Versus)
                Text(g, "← / → 移动  ·  ↑ / Z 旋转  ·  ↓ 加速  ·  空格落底", _small, Muted, new(397, FooterY, 442, 39));
            string recordLabel = view.Stage == RoundStage.Ready ? "开局后自动录制" :
                $"{(view.Stage == RoundStage.Finished ? "录像" : "录制")}  {TimeText(tick, tenths: true)}";
            Pill(g, new(843, FooterY, 165, 39), recordLabel, Muted);
        }
    }

    private static string TimeText(int tick, bool tenths = false)
    {
        int seconds = tick / GameRound.TicksPerSecond;
        string time = $"{seconds / 60:D2}:{seconds % 60:D2}";
        return tenths ? $"{time}.{tick % GameRound.TicksPerSecond * 10 / GameRound.TicksPerSecond}" : time;
    }

    private void DrawInstructions(Graphics g, ScreenState view)
    {
        Round(g, new(32, 156, 270, 468), Panel, Stroke);
        string title = view.Replay is not null ? "回放操作" : view.Round.Mode == GameMode.Spectate ? "观战指南" : "键盘操作";
        var controls = view.Replay is not null ? ReplayControls : view.Round.Mode == GameMode.Spectate ? SpectateControls : PlayerControls;
        Text(g, title, _heading, Light, new(49, 174, 238, 32));
        for (int i = 0; i < controls.Length; i++)
        {
            int y = 221 + 49 * i;
            var chip = new RectangleF(50, y, 78, 32);
            Round(g, chip, C(0x1B2A3C), Stroke, 7);
            Center(g, controls[i].Key, _small, Light, chip);
            Text(g, controls[i].Action, _body, Muted, new(144, y, 140, 32));
        }
        Fill(g, new(50, 535, 234, 1), Stroke);
        Text(g, "12 列 × 16 行", _body, Light, new(50, 546, 234, 26));
        Text(g, "每消 1 行获得 100 分", _small, Muted, new(50, 577, 234, 23));
    }

    private void DrawSide(Graphics g, ScreenState view, GameState game, int boardX, RectangleF card, bool ai, bool secondary)
    {
        var (title, hint) = view.Stage switch
        {
            RoundStage.Ready => (secondary ? "AI 就绪" : "准备开始", "按 Enter 开始，F9 调整倍速"),
            RoundStage.Paused => (view.Replay is null ? "游戏暂停" : "回放暂停", "按 Enter 或 P 继续"),
            RoundStage.Finished when view.Replay is { } playback =>
                (playback.Fault is null ? "回放结束" : "回放中断", playback.Fault is null ? "按 R 从头播放，F7 返回" : "按 F7 返回，或打开其他录像"),
            RoundStage.Finished => (view.Round.Outcome is { } o ? OutcomeName(o) : "游戏结束", "按 R 重新开始"),
            _ => game.IsOver ? ("棋盘已满", "另一方可继续比赛") : (null, "")
        };
        DrawBoard(g, game, boardX, title, secondary ? "" : hint);
        DrawStats(g, game, card, ai);
    }

    private void DrawBoard(Graphics g, GameState game, int x, string? title, string hint)
    {
        var board = new RectangleF(x, 166, GameState.Columns * Tile, GameState.Rows * Tile);
        Round(g, RectangleF.Inflate(board, 10, 10), C(0x111B28), Stroke);
        Fill(g, board, C(0x0B1420));
        using (var grid = new Pen(C(0x202D40)))
        {
            for (int col = 0; col <= GameState.Columns; col++)
                g.DrawLine(grid, board.X + col * Tile, board.Y, board.X + col * Tile, board.Bottom);
            for (int row = 0; row <= GameState.Rows; row++)
                g.DrawLine(grid, board.X, board.Y + row * Tile, board.Right, board.Y + row * Tile);
        }
        for (int row = 0; row < GameState.Rows; row++)
            for (int col = 0; col < GameState.Columns; col++)
            {
                Tetromino kind = game[col, row];
                if (kind != Tetromino.Empty)
                    Block(g, board.X + col * Tile, board.Y + row * Tile, Tile, kind, false);
            }
        if (!game.IsOver)
        {
            BoardPiece(g, board, game.Landing, true);
            BoardPiece(g, board, game.Active, false);
        }
        if (title is null) return;

        Fill(g, board, Color.FromArgb(130, Backdrop));
        float h = hint.Length == 0 ? 76 : 116;
        var overlay = new RectangleF(board.X + 22, board.Y + (board.Height - h) / 2, board.Width - 44, h);
        Round(g, overlay, Panel, Stroke, 14);
        if (hint.Length == 0) Center(g, title, _overlay, Light, overlay);
        else
        {
            Center(g, title, _overlay, Light, new(overlay.X, overlay.Y + 14, overlay.Width, 52));
            Center(g, hint, _body, Muted, new(overlay.X, overlay.Y + 67, overlay.Width, 31));
        }
    }

    private static void BoardPiece(Graphics g, RectangleF board, Piece piece, bool ghost)
    {
        foreach (var cell in piece.Cells)
            Block(g, board.X + (piece.X + cell.X) * Tile, board.Y + (piece.Y + cell.Y) * Tile, Tile, piece.Kind, ghost);
    }

    private void DrawStats(Graphics g, GameState game, RectangleF card, bool ai)
    {
        Round(g, card, Panel, Stroke);
        RectangleF Row(int y, int h) => new(card.X, card.Y + y, card.Width, h);
        Color accent = ai ? Violet : Mint;
        Center(g, ai ? "AI" : "玩家", _heading, accent, Row(11, 36));
        Center(g, "本局分数", _small, Muted, Row(54, 26));
        DrawHex(g, game.Score, Row(80, 49), accent);
        Fill(g, new(card.X + 11, card.Y + 140, card.Width - 22, 1), Stroke);
        Center(g, "等级", _small, Muted, Row(154, 26));
        Center(g, game.Level.ToString("D2"), _number, Light, Row(184, 38));
        Center(g, "已消行", _small, Muted, Row(238, 26));
        Center(g, game.Lines.ToString("D2"), _number, Light, Row(268, 37));
        Fill(g, new(card.X + 11, card.Y + 320, card.Width - 22, 1), Stroke);
        Center(g, "下一个方块", _small, Muted, Row(330, 28));
        DrawPreview(g, game.Next, new(card.X + 9, card.Y + 363, card.Width - 18, 88), card.Width < 150 ? 18 : 29);
    }

    private void DrawHex(Graphics g, long score, RectangleF area, Color ink)
    {
        string value = $"0x{score:X4}";
        float usable = area.Width - 14;
        var font = area.Width > 200 && value.Length * 20 <= usable ? _digit :
            value.Length * 14 <= usable ? _number : value.Length * 11 <= usable ? _compact : _tiny;
        Center(g, value, font, ink, area);
    }

    private static void DrawPreview(Graphics g, Tetromino kind, RectangleF preview, int size)
    {
        Round(g, preview, C(0x0D1724), Stroke, 8);
        var cells = new Piece(kind, 0, 0).Cells;
        int minX = 4, maxX = 0, minY = 4, maxY = 0;
        foreach (var cell in cells)
        {
            minX = Math.Min(minX, cell.X); maxX = Math.Max(maxX, cell.X);
            minY = Math.Min(minY, cell.Y); maxY = Math.Max(maxY, cell.Y);
        }
        float x = preview.X + (preview.Width - size * (maxX - minX + 1)) / 2;
        float y = preview.Y + (preview.Height - size * (maxY - minY + 1)) / 2;
        foreach (var cell in cells) Block(g, x + (cell.X - minX) * size, y + (cell.Y - minY) * size, size, kind, false);
    }

    private void Pill(Graphics g, RectangleF area, string text, Color ink)
    {
        Round(g, area, Panel, Stroke, 10);
        Center(g, text, _body, ink, area);
    }

    private static void Block(Graphics g, float x, float y, int size, Tetromino kind, bool ghost)
    {
        Color color = Palette[(int)kind];
        var tile = new RectangleF(x + 2, y + 2, size - 4, size - 4);
        if (ghost)
        {
            using var pen = new Pen(Color.FromArgb(154, color), 1.3f);
            g.DrawRectangle(pen, tile.X, tile.Y, tile.Width, tile.Height);
            return;
        }
        Round(g, tile, color, radius: 4);
        Fill(g, new(tile.X + 3, tile.Y + 2, tile.Width - 6, 2), Color.FromArgb(120, Color.White));
        Fill(g, new(tile.X + 3, tile.Bottom - 4, tile.Width - 6, 2), Color.FromArgb(62, Backdrop));
    }

    private static Color C(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

    private void Text(Graphics g, string text, Font font, Color color, RectangleF area)
    {
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, area, _left);
    }

    private void Center(Graphics g, string text, Font font, Color color, RectangleF area)
    {
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, area, _center);
    }

    private static void Fill(Graphics g, RectangleF area, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, area);
    }

    private static void Round(Graphics g, RectangleF r, Color fill, Color? stroke = null, float radius = 13)
    {
        using var path = new GraphicsPath();
        float d = 2 * radius;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (stroke is { } outline)
        {
            using var pen = new Pen(outline);
            g.DrawPath(pen, path);
        }
    }

    public void Dispose()
    {
        _title.Dispose(); _heading.Dispose(); _body.Dispose(); _small.Dispose(); _overlay.Dispose();
        _digit.Dispose(); _number.Dispose(); _compact.Dispose(); _tiny.Dispose(); _left.Dispose(); _center.Dispose();
    }
}

