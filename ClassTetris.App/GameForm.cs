using System.Diagnostics;
using ClassTetris.Core;

namespace ClassTetris.App;

internal enum Command { None, Primary, Restart, ToggleAuto }

internal sealed class GameForm : Form
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
    private readonly HashSet<Keys> _pressed = [];
    private readonly GamePainter _painter = new();
    private readonly ScoreSession _scores;
    private GameState _game = new();
    private GameAction[] _aiPlan = [];
    private int _aiStep, _direction;
    private bool _started, _auto, _softDrop, _closing, _allowExit;
    private long _lastFrame, _aiAt, _horizontalAt, _softAt;
    private Command _hover;

    public GameForm(HighScoreStore store)
    {
        _scores = new ScoreSession(store);
        Text = "俄罗斯方块 · Class Tetris";
        AccessibleName = "俄罗斯方块游戏";
        AccessibleDescription = "回车开始，方向键移动和旋转，空格落底，P 暂停，R 重开，F2 切换 AI。";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(GamePainter.Width, GamePainter.Height);
        MinimumSize = new Size(640, 490);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _timer.Tick += (_, _) => Frame();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _lastFrame = _clock.ElapsedMilliseconds;
        _timer.Start();
    }

    private bool Playing => _started && !_game.IsPaused && !_game.IsOver;
    private bool Manual => Playing && !_auto;

    private void Frame()
    {
        long now = _clock.ElapsedMilliseconds;
        int elapsed = (int)Math.Min(100, now - _lastFrame);
        _lastFrame = now;
        if (Playing)
        {
            if (_auto) PlayAi(now);
            else
            {
                if (_direction != 0 && now >= _horizontalAt)
                {
                    Apply(_direction < 0 ? GameAction.Left : GameAction.Right);
                    _horizontalAt = now + 58;
                }
                if (_softDrop && now >= _softAt)
                {
                    Apply(GameAction.Down);
                    _softAt = now + 42;
                }
                var before = (_game.Active, _game.PiecesPlaced);
                _game.Advance(elapsed);
                if (before != (_game.Active, _game.PiecesPlaced))
                {
                    ObserveScore();
                    Invalidate();
                }
            }
        }
        if (_scores.Poll(now)) Invalidate();
    }

    private void PlayAi(long now)
    {
        if (now < _aiAt) return;
        if (_aiStep >= _aiPlan.Length)
        {
            _aiPlan = AutoPlayer.FindPlan(_game);
            _aiStep = 0;
        }
        // No extra gravity while the plan is being replayed; every step still obeys normal collision rules.
        if (_aiStep < _aiPlan.Length && !Apply(_aiPlan[_aiStep++])) _aiStep = _aiPlan.Length;
        _aiAt = now + 42;
    }

    private bool Apply(GameAction action)
    {
        if (!_game.TryApply(action)) return false;
        ObserveScore();
        Invalidate();
        return true;
    }

    private void ObserveScore()
    {
        if (_started) _scores.Observe(_game.Score);
    }

    private void RunCommand(Command command)
    {
        if (command == Command.None || _closing) return;
        switch (command)
        {
            case Command.Primary:
                if (!_started || _game.IsOver) StartGame();
                else SetPaused(!_game.IsPaused);
                break;
            case Command.Restart:
                StartGame();
                break;
            case Command.ToggleAuto:
                ObserveScore();
                _auto = !_auto;
                ClearMotion();
                ResetAi();
                if (_auto)
                {
                    if (!_started || _game.IsOver) StartGame();
                }
                break;
        }
        Invalidate();
    }

    private void StartGame()
    {
        ObserveScore();
        // The first preview already belongs to the pending first game.
        if (_started) _game = new GameState();
        _started = true;
        ClearMotion();
        ResetAi();
        _lastFrame = _clock.ElapsedMilliseconds;
    }

    private void SetPaused(bool paused)
    {
        if (!_started || _game.IsOver || paused == _game.IsPaused) return;
        _game.SetPaused(paused);
        ClearMotion();
        _lastFrame = _clock.ElapsedMilliseconds;
        Invalidate();
    }

    private void ResetAi()
    {
        _aiPlan = [];
        _aiStep = 0;
        _aiAt = 0;
    }

    private static bool IsGameKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Down or Keys.Up or
        Keys.A or Keys.D or Keys.S or Keys.W or Keys.X or Keys.Z or Keys.Space or Keys.Enter or
        Keys.P or Keys.Escape or Keys.R or Keys.F2;

    protected override bool IsInputKey(Keys keyData) => IsGameKey(keyData & Keys.KeyCode) || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!IsGameKey(e.KeyCode) || (e.Modifiers & (Keys.Control | Keys.Alt)) != 0)
        {
            base.OnKeyDown(e);
            return;
        }
        e.Handled = true;
        if (_closing || !_pressed.Add(e.KeyCode)) return;
        switch (e.KeyCode)
        {
            case Keys.Enter when !Playing: RunCommand(Command.Primary); break;
            case Keys.P or Keys.Escape: SetPaused(!_game.IsPaused); break;
            case Keys.R: RunCommand(Command.Restart); break;
            case Keys.F2: RunCommand(Command.ToggleAuto); break;
            case Keys.Up or Keys.X or Keys.W when Manual: Apply(GameAction.Clockwise); break;
            case Keys.Z when Manual: Apply(GameAction.Counterclockwise); break;
            case Keys.Space when Manual: Apply(GameAction.HardDrop); break;
            default: SyncMotion(); break;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (_pressed.Remove(e.KeyCode)) SyncMotion();
        base.OnKeyUp(e);
    }

    private void SyncMotion()
    {
        if (!Manual || _closing) return;
        long now = _clock.ElapsedMilliseconds;
        bool left = _pressed.Contains(Keys.Left) || _pressed.Contains(Keys.A);
        bool right = _pressed.Contains(Keys.Right) || _pressed.Contains(Keys.D);
        int dx = (right ? 1 : 0) - (left ? 1 : 0);
        if (dx != _direction)
        {
            _direction = dx;
            if (dx != 0) Apply(dx < 0 ? GameAction.Left : GameAction.Right);
            _horizontalAt = now + 150;
        }
        bool down = _pressed.Contains(Keys.Down) || _pressed.Contains(Keys.S);
        if (down && !_softDrop)
        {
            Apply(GameAction.Down);
            _softAt = now + 42;
        }
        _softDrop = down;
    }

    private void ClearMotion()
    {
        _pressed.RemoveWhere(key => key is Keys.Left or Keys.Right or Keys.Down or Keys.A or Keys.D or Keys.S);
        _direction = 0;
        _softDrop = false;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        _pressed.Clear();
        if (Playing) SetPaused(true);
    }

    protected override void OnResizeBegin(EventArgs e)
    {
        base.OnResizeBegin(e);
        if (Playing) SetPaused(true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(GamePainter.HitTest(ClientSize, e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(Command.None);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left) RunCommand(GamePainter.HitTest(ClientSize, e.Location));
    }

    private void SetHover(Command hover)
    {
        if (hover == _hover) return;
        _hover = hover;
        Cursor = hover == Command.None ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var (best, notice) = _scores.Display;
        _painter.Paint(e.Graphics, ClientSize, _game, _started, _auto, best, notice, _hover);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || _allowExit || e.CloseReason == CloseReason.WindowsShutDown) return;
        ObserveScore();
        if (!_scores.NeedsFlush) return;
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        _timer.Stop();
        _ = FinishCloseAsync();
    }

    private async Task FinishCloseAsync()
    {
        await Task.Yield();
        await Task.WhenAny(_scores.FlushAsync(), Task.Delay(400));
        _allowExit = true;
        if (!IsDisposed) Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _painter.Dispose();
        }
        base.Dispose(disposing);
    }
}
