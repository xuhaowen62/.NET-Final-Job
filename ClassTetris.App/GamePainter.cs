using System.Drawing.Drawing2D;
using System.Drawing.Text;
using ClassTetris.Core;

namespace ClassTetris.App;

internal sealed class GamePainter : IDisposable
{
    public const int Width = 960;
    public const int Height = 696;
    private const int Tile = 32;
    private static readonly RectangleF Board = new(288, 119, GameState.Columns * Tile, GameState.Rows * Tile);
    private static readonly RectangleF PrimaryButton = new(732, 349, 180, 42);
    private static readonly RectangleF RestartButton = new(732, 400, 180, 42);
    private static readonly RectangleF AiButton = new(732, 451, 180, 42);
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
    private static readonly (string Keys, string Action)[] Controls =
    [
        ("←  →", "左右移动"), ("↓", "加速下落"), ("↑ / X", "顺时针旋转"),
        ("Z", "逆时针旋转"), ("Space", "直接落底"), ("P", "暂停 / 继续")
    ];

    private readonly Font _title = new("Microsoft YaHei UI", 36, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _heading = new("Microsoft YaHei UI", 17, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _body = new("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _small = new("Microsoft YaHei UI", 12, FontStyle.Regular, GraphicsUnit.Pixel);
    private readonly Font _overlay = new("Microsoft YaHei UI", 29, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _digit = new("Consolas", 38, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _number = new("Consolas", 27, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly Font _compact = new("Consolas", 18, FontStyle.Bold, GraphicsUnit.Pixel);
    private readonly StringFormat _center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    private static (float Scale, float X, float Y) Layout(Size size)
    {
        float scale = Math.Min(size.Width / (float)Width, size.Height / (float)Height);
        return (scale, (size.Width - Width * scale) / 2, (size.Height - Height * scale) / 2);
    }

    public static Command HitTest(Size surface, Point location)
    {
        var (scale, x, y) = Layout(surface);
        if (scale <= 0) return Command.None;
        var logical = new PointF((location.X - x) / scale, (location.Y - y) / scale);
        return PrimaryButton.Contains(logical) ? Command.Primary
            : RestartButton.Contains(logical) ? Command.Restart
            : AiButton.Contains(logical) ? Command.ToggleAuto : Command.None;
    }

    public void Paint(Graphics g, Size surface, GameState game, bool started, bool auto,
        long highScore, string? notice, Command hover)
    {
        g.Clear(Backdrop);
        var (scale, x, y) = Layout(surface);
        if (scale <= 0) return;
        g.TranslateTransform(x, y);
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var area = new Rectangle(0, 0, Width, Height);
        using (var gradient = new LinearGradientBrush(area, C(0x132432), Backdrop, 81f))
            g.FillRectangle(gradient, area);
        var (label, labelColor) = !started ? ("等待开始", Muted) : game.IsOver ? ("游戏结束", Amber) :
            game.IsPaused ? ("已暂停", Amber) : auto ? ("AI 托管中", Violet) : ("进行中", Mint);
        Text(g, "C#  /  课程设计", _small, Mint, 32, 20);
        Text(g, "俄罗斯方块", _title, Light, 29, 39);
        Text(g, "CLASS TETRIS", _body, Muted, 232, 59);
        Pill(g, new(714, 41, 90, 31), "12 × 16", Muted);
        Pill(g, new(814, 41, 116, 31), label, labelColor);

        DrawStats(g, game);
        DrawInstructions(g);
        DrawBoard(g, game, started);
        DrawNext(g, game.Next);
        DrawActions(g, game, started, auto, hover);

        Round(g, new(714, 550, 216, 100), Panel, Stroke);
        Text(g, "历史最高分", _body, Muted, 732, 565);
        Text(g, "本地 XML", _small, Muted, 850, 566);
        DrawHex(g, highScore, 731, 591, true);

        using var dot = new SolidBrush(notice is null ? Mint : Amber);
        g.FillEllipse(dot, 32, 675, 7, 7);
        Text(g, notice ?? "高分自动保存在本机  ·  XML 存档", _small, notice is null ? Muted : Amber, 46, 669);
    }

    private void DrawStats(Graphics g, GameState game)
    {
        Round(g, new(30, 100, 216, 245), Panel, Stroke);
        Text(g, "本局分数", _heading, Light, 47, 121);
        DrawHex(g, game.Score, 45, 158, false);
        Text(g, "十六进制 / HEX", _small, Muted, 48, 212);
        using (var pen = new Pen(Stroke)) g.DrawLine(pen, 48, 239, 228, 239);
        Text(g, "等级", _body, Muted, 47, 256);
        Text(g, "已消行", _body, Muted, 145, 256);
        Text(g, game.Level.ToString("D2"), _number, Light, 47, 281);
        Text(g, game.Lines.ToString("D2"), _number, Light, 144, 281);
    }

    private void DrawHex(Graphics g, long score, int x, int y, bool compact)
    {
        string value = $"0x{score:X4}";
        var font = value.Length > (compact ? 11 : 8) ? _compact : compact ? _number : _digit;
        Text(g, value, font, Mint, x, y);
    }

    private void DrawInstructions(Graphics g)
    {
        Round(g, new(30, 360, 216, 290), Panel, Stroke);
        Text(g, "键盘操作", _heading, Light, 47, 378);
        for (int i = 0; i < Controls.Length; i++)
        {
            int y = 416 + 37 * i;
            var chip = new RectangleF(47, y, 68, 26);
            Round(g, chip, C(0x1B2A3C), Stroke, 6);
            Center(g, Controls[i].Keys, _small, Light, chip);
            Text(g, Controls[i].Action, _body, Muted, 124, y + 4);
        }
    }

    private void DrawBoard(Graphics g, GameState game, bool started)
    {
        Round(g, new(266, 100, 428, 550), C(0x111B28), Stroke);
        Fill(g, Board, C(0x0B1420));
        using (var grid = new Pen(C(0x202D40)))
        {
            for (int col = 0; col <= GameState.Columns; col++)
                g.DrawLine(grid, Board.X + col * Tile, Board.Top, Board.X + col * Tile, Board.Bottom);
            for (int row = 0; row <= GameState.Rows; row++)
                g.DrawLine(grid, Board.Left, Board.Y + row * Tile, Board.Right, Board.Y + row * Tile);
        }
        for (int row = 0; row < GameState.Rows; row++)
            for (int col = 0; col < GameState.Columns; col++)
                if (game[col, row] != Tetromino.Empty)
                    Block(g, Board.X + col * Tile, Board.Y + row * Tile, Tile, game[col, row], false);

        if (started && !game.IsOver)
        {
            if (game.Landing != game.Active) BoardPiece(g, game.Landing, true);
            BoardPiece(g, game.Active, false);
        }
        if (started && !game.IsPaused && !game.IsOver) return;

        var (code, title, hint) = !started ? ("READY", "准备开始", "按 Enter 或点击「开始游戏」") : game.IsOver
            ? ("GAME OVER", "游戏结束", "按 R 或点击「再玩一局」")
            : ("PAUSED", "游戏暂停", "按 Enter / P 或点击「继续游戏」");
        Fill(g, Board, Color.FromArgb(167, Backdrop));
        Round(g, new(325, 301, 310, 149), Panel, Stroke, 15);
        Center(g, code, _small, Mint, new(325, 319, 310, 20));
        Center(g, title, _overlay, Light, new(325, 347, 310, 40));
        Center(g, hint, _body, Muted, new(325, 400, 310, 22));
    }

    private static void BoardPiece(Graphics g, Piece piece, bool ghost)
    {
        foreach (var cell in piece.Cells)
            Block(g, Board.X + (piece.X + cell.X) * Tile, Board.Y + (piece.Y + cell.Y) * Tile, Tile, piece.Kind, ghost);
    }

    private void DrawNext(Graphics g, Tetromino kind)
    {
        Round(g, new(714, 100, 216, 194), Panel, Stroke);
        Text(g, "下一个方块", _heading, Light, 731, 121);
        Text(g, "NEXT", _small, Muted, 875, 124);
        var preview = new RectangleF(732, 155, 180, 119);
        Round(g, preview, C(0x0D1724), Stroke, 8);
        var cells = new Piece(kind, 0, 0).Cells;
        int minX = 4, maxX = 0, minY = 4, maxY = 0;
        foreach (var cell in cells)
        {
            minX = Math.Min(minX, cell.X); maxX = Math.Max(maxX, cell.X);
            minY = Math.Min(minY, cell.Y); maxY = Math.Max(maxY, cell.Y);
        }
        const int size = 29;
        float x = preview.X + (preview.Width - size * (maxX - minX + 1)) / 2;
        float y = preview.Y + (preview.Height - size * (maxY - minY + 1)) / 2;
        foreach (var cell in cells) Block(g, x + (cell.X - minX) * size, y + (cell.Y - minY) * size, size, kind, false);
    }

    private void DrawActions(Graphics g, GameState game, bool started, bool auto, Command hover)
    {
        Round(g, new(714, 309, 216, 226), Panel, Stroke);
        Text(g, "游戏控制", _heading, Light, 731, 322);
        var (label, key) = !started ? ("开始游戏", "Enter") : game.IsOver ? ("再玩一局", "Enter") :
            game.IsPaused ? ("继续游戏", "Enter") : ("暂停游戏", "P");
        Button(g, PrimaryButton, label, key, hover == Command.Primary ? C(0xA1F7E2) : Mint, Backdrop);
        Button(g, RestartButton, "重新开始", "R", hover == Command.Restart ? C(0x304460) : C(0x213149), Light);
        Button(g, AiButton, auto ? "AI 托管：开" : "AI 托管：关", "F2",
            auto ? C(0x463563) : hover == Command.ToggleAuto ? C(0x304460) : C(0x213149), auto ? Violet : Light);
        Text(g, auto ? "托管沿用当前棋盘与分数" : "可随时切换 AI 托管", _small, Muted, 732, 508);
    }

    private void Button(Graphics g, RectangleF r, string label, string key, Color fill, Color ink)
    {
        Round(g, r, fill, radius: 8);
        Text(g, label, _body, ink, r.X + 13, r.Y + 11);
        Center(g, key, _small, ink, new(r.Right - 54, r.Y, 46, r.Height));
    }

    private void Pill(Graphics g, RectangleF r, string text, Color ink)
    {
        Round(g, r, Panel, Stroke, 10);
        Center(g, text, _body, ink, r);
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

    private static void Text(Graphics g, string text, Font font, Color color, float x, float y)
    {
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, x, y);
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
        _digit.Dispose(); _number.Dispose(); _compact.Dispose(); _center.Dispose();
    }
}
