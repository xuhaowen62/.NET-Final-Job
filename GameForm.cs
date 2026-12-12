using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using ClassTetris.Core;

namespace ClassTetris.App;

internal enum Command { None, Primary, Restart, Solo, Versus, Spectate, SaveReplay, OpenReplay, ExitReplay, Speed, GameSpeed }
internal enum RoundStage { Ready, Running, Paused, Finished }
internal readonly record struct ScreenState(GameRound Round, RoundStage Stage, ReplayPlayback? Replay, double Rate, bool Busy, double GameSpeed);

internal sealed class GameForm : Form
{
    private static readonly double[] ReplayRates = [0.5, 1, 2, 4];
    private static readonly double[] GameSpeeds = [1, 2, 4];
    private int _gameSpeedIndex;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
    private readonly HashSet<Keys> _pressed = [];
    private readonly GamePainter _painter = new();
    private readonly ScoreSession _scores;
    private readonly ProgressStore _progress;
    private LiveRound _live = new(GameMode.Solo, Random.Shared.Next());
    private ReplayPlayback? _replay;
    private int _speedIndex = 1, _direction;
    private bool _started, _paused, _replayPaused, _softDrop, _fileBusy, _fileWarning, _closing, _allowExit;
    private bool _hasSavedProgress;
    private long _lastFrame, _horizontalAt, _softAt;
    private double _unspentMs;
    private string? _fileNotice;
    private Command _hover;

    public GameForm(HighScoreStore store, ProgressStore progress)
    {
        _scores = new ScoreSession(store);
        _progress = progress;
        Text = "俄罗斯方块";
        AccessibleName = "俄罗斯方块游戏";
        AccessibleDescription = "回车开始。F1 单人，F2 人机对战，F3 AI 观战。方向键移动和旋转，空格落底，P 暂停，R 重开。F5 保存录像，F6 打开回放，F7 退出回放，F8 切换倍速。";
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(640, 490);
        var desktop = Screen.PrimaryScreen?.WorkingArea.Size ?? new Size(1100, 800);
        ClientSize = new Size(Math.Min(GamePainter.Width, desktop.Width - 32),
            Math.Min(GamePainter.Height, desktop.Height - 64));
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _timer.Tick += (_, _) => Frame();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _lastFrame = _clock.ElapsedMilliseconds;
        _timer.Start();
        _ = OfferResumeAsync();
    }

    private async Task OfferResumeAsync()
    {
        _fileBusy = true;
        _fileNotice = "正在检查上局进度…";
        Invalidate();
        var (saved, notice) = await Task.Run(_progress.Load);
        if (IsDisposed || _closing) return;

        _fileNotice = notice;
        _fileWarning = notice is not null;
        if (saved is not null)
        {
            var resume = new TaskDialogButton("继续上局");
            var restart = new TaskDialogButton("重新开始");
            var choice = TaskDialog.ShowDialog(this, new TaskDialogPage
            {
                Caption = "恢复游戏进度",
                Heading = "发现未完成的对局",
                Text = "可以继续上局，或放弃旧进度并以相同模式开始新的一局。",
                DefaultButton = resume,
                Buttons = { resume, restart }
            });
            if (IsDisposed || _closing) return;
            _hasSavedProgress = true;
            if (choice == resume)
            {
                _live = saved;
                _started = _paused = true;
                ObserveRound();
            }
            else if (choice == restart) StartRound(saved.Round.Mode, start: true);
            else _hasSavedProgress = false;
        }
        _fileBusy = false;
        ResetControls();
        Invalidate();
    }

    private GameRound Round => _replay?.Round ?? _live.Round;
    private RoundStage Stage => _replay is { } replay
        ? replay.Finished ? RoundStage.Finished : _replayPaused ? RoundStage.Paused : RoundStage.Running
        : !_started ? RoundStage.Ready : Round.IsOver ? RoundStage.Finished : _paused ? RoundStage.Paused : RoundStage.Running;
    private ScreenState View => new(Round, Stage, _replay, ReplayRates[_speedIndex], _fileBusy || _closing, GameSpeeds[_gameSpeedIndex]);
    private bool Playing => !_closing && !_fileBusy && Stage == RoundStage.Running;
    private bool Manual => _replay is null && Round.Mode != GameMode.Spectate && !Round.Main.IsOver && Playing;

    private (Piece, int, Piece?, int?, int, RoundStage) Picture =>
        (Round.Main.Active, Round.Main.PiecesPlaced, Round.Opponent?.Active, Round.Opponent?.PiecesPlaced,
            Round.Tick / (GameRound.TicksPerSecond / 10), Stage);

    private void Frame()
    {
        long now = _clock.ElapsedMilliseconds;
        int elapsed = (int)Math.Min(100, now - _lastFrame);
        _lastFrame = now;
        if (Playing)
        {
            var before = Picture;
            if (Manual)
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
            }

            _unspentMs += elapsed * (_replay is null ? GameSpeeds[_gameSpeedIndex] : ReplayRates[_speedIndex]);
            while (_unspentMs >= GameRound.StepMs && Playing)
            {
                _unspentMs -= GameRound.StepMs;
                if (_replay is { } replay) replay.Step();
                else _live.Step();
            }
            if (before != Picture)
            {
                if (_replay is null) ObserveRound();
                Invalidate();
            }
        }
        if (_scores.Poll(now)) Invalidate();
    }

    private void Apply(GameAction action)
    {
        if (!Manual || !_live.ApplyHuman(action)) return;
        ObserveRound();
        Invalidate();
    }

    private void ObserveRound()
    {
        if (_started) _scores.Observe(Math.Max(_live.Round.Main.Score, _live.Round.Opponent?.Score ?? 0));
        if (_live.Round.IsOver) DiscardSavedProgress();
    }

    private void DiscardSavedProgress()
    {
        if (!_hasSavedProgress) return;
        var notice = _progress.Clear();
        _hasSavedProgress = notice is not null;
        if (notice is null) return;
        _fileNotice = notice;
        _fileWarning = true;
    }

    private void RunCommand(Command command)
    {
        if (command == Command.None || _closing || _fileBusy) return;
        switch (command)
        {
            case Command.Primary:
                if (Stage is RoundStage.Ready or RoundStage.Finished) Restart();
                else SetPaused(Stage == RoundStage.Running);
                break;
            case Command.Restart:
                Restart();
                break;
            case Command.Solo or Command.Versus or Command.Spectate when _replay is null:
                var mode = command == Command.Versus ? GameMode.Versus :
                    command == Command.Spectate ? GameMode.Spectate : GameMode.Solo;
                if (_live.Round.Mode != mode) StartRound(mode, start: false);
                break;
            case Command.SaveReplay when _replay is null && _started:
                _ = ChooseReplayAsync(save: true);
                break;
            case Command.OpenReplay:
                _ = ChooseReplayAsync(save: false);
                break;
            case Command.ExitReplay when _replay is not null:
                _replay = null;
                _fileNotice = null;
                ResetControls();
                break;
            case Command.Speed when _replay is not null:
                _speedIndex = (_speedIndex + 1) % ReplayRates.Length;
                break;
            case Command.GameSpeed when _replay is null && Stage is (RoundStage.Ready or RoundStage.Paused):
                _gameSpeedIndex = (_gameSpeedIndex + 1) % GameSpeeds.Length;
                break;
        }
        Invalidate();
    }

    private void Restart()
    {
        if (_replay is { } replay)
        {
            replay.Restart();
            _replayPaused = false;
            _fileNotice = null;
            ResetControls();
        }
        else StartRound(_live.Round.Mode, start: true);
    }

    private void StartRound(GameMode mode, bool start)
    {
        // Keep the first preview when starting the round that was already prepared.
        if (_started || _live.Round.Mode != mode) _live = new(mode, Random.Shared.Next());
        _started = start;
        _paused = false;
        _fileNotice = null;
        DiscardSavedProgress();
        ResetControls();
    }

    private void SetPaused(bool paused)
    {
        if (Stage is RoundStage.Ready or RoundStage.Finished) return;
        if (_replay is not null) _replayPaused = paused;
        else _paused = paused;
        ResetControls();
        Invalidate();
    }

    private void ResetControls()
    {
        _pressed.RemoveWhere(key => key is Keys.Left or Keys.Right or Keys.Down or Keys.A or Keys.D or Keys.S);
        _direction = 0;
        _softDrop = false;
        _lastFrame = _clock.ElapsedMilliseconds;
        _unspentMs = 0;
    }

    private async Task ChooseReplayAsync(bool save)
    {
        SetPaused(true);
        _fileBusy = true;
        _fileNotice = null;
        _fileWarning = false;
        SetHover(Command.None);
        Invalidate();
        try
        {
            using FileDialog dialog = save
                ? new SaveFileDialog { Title = "保存本局录像", FileName = $"俄罗斯方块-{DateTime.Now:yyyyMMdd-HHmmss}" }
                : new OpenFileDialog { Title = "打开对局回放", CheckFileExists = true };
            dialog.Filter = $"俄罗斯方块录像 (*.{ReplayFile.Extension})|*.{ReplayFile.Extension}";
            dialog.DefaultExt = ReplayFile.Extension;
            dialog.RestoreDirectory = true;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            string path = dialog.FileName;
            _fileNotice = save ? "正在保存录像…" : "正在读取回放…";
            Invalidate();
            if (save)
            {
                var clip = _live.Capture();
                await Task.Run(() => ReplayFile.Save(path, clip));
                _fileNotice = "录像已保存。";
            }
            else
            {
                var playback = await Task.Run(() => new ReplayPlayback(ReplayFile.Load(path)));
                if (IsDisposed || _closing) return;
                if (playback.Fault is { } fault) throw new InvalidDataException(fault);
                _replay = playback;
                _replayPaused = !ContainsFocus;
                _speedIndex = 1;
                _fileNotice = null;
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            JsonException or ArgumentException or NotSupportedException or ExternalException or System.Security.SecurityException)
        {
            _fileWarning = true;
            _fileNotice = ex switch
            {
                InvalidDataException => ex.Message,
                JsonException => "回放文件格式无效。",
                _ => save ? "录像无法保存，请检查文件占用或目录权限。" : "回放无法读取，请检查文件是否存在或被占用。"
            };
        }
        finally
        {
            _fileBusy = false;
            if (!IsDisposed && !_closing)
            {
                ResetControls();
                Invalidate();
            }
        }
    }

    private static bool IsGameKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Down or Keys.Up or
    Keys.A or Keys.D or Keys.S or Keys.W or Keys.X or Keys.Z or Keys.Space or Keys.Enter or
    Keys.P or Keys.Escape or Keys.R or Keys.F1 or Keys.F2 or Keys.F3 or Keys.F5 or Keys.F6 or Keys.F7 or Keys.F8 or Keys.F9;

    protected override bool IsInputKey(Keys keyData) => IsGameKey(keyData & Keys.KeyCode) || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!IsGameKey(e.KeyCode) || (e.Modifiers & (Keys.Control | Keys.Alt)) != 0)
        {
            base.OnKeyDown(e);
            return;
        }
        e.Handled = true;
        if (_closing || _fileBusy || !_pressed.Add(e.KeyCode)) return;
        switch (e.KeyCode)
        {
            case Keys.Enter when !Playing: RunCommand(Command.Primary); break;
            case Keys.P or Keys.Escape: SetPaused(Playing); break;
            case Keys.R: RunCommand(Command.Restart); break;
            case Keys.F1: RunCommand(Command.Solo); break;
            case Keys.F2: RunCommand(Command.Versus); break;
            case Keys.F3: RunCommand(Command.Spectate); break;
            case Keys.F5: RunCommand(Command.SaveReplay); break;
            case Keys.F6: RunCommand(Command.OpenReplay); break;
            case Keys.F7: RunCommand(Command.ExitReplay); break;
            case Keys.F8: RunCommand(Command.Speed); break;
            case Keys.F9: RunCommand(Command.GameSpeed); break;
            case Keys.Up or Keys.X or Keys.W: Apply(GameAction.Clockwise); break;
            case Keys.Z: Apply(GameAction.Counterclockwise); break;
            case Keys.Space: Apply(GameAction.HardDrop); break;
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
        if (!Manual) return;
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
        SetHover(GamePainter.HitTest(ClientSize, e.Location, View));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(Command.None);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left) RunCommand(GamePainter.HitTest(ClientSize, e.Location, View));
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
        _painter.Paint(e.Graphics, ClientSize, View, best, notice, _fileNotice, _fileWarning, _hover);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || _allowExit || e.CloseReason == CloseReason.WindowsShutDown) return;
        // Save the actual game, not the board currently displayed by replay mode.
        bool saveCurrent = _started && !_live.Round.IsOver;
        if (!saveCurrent && !_hasSavedProgress && !_scores.NeedsFlush && !_closing) return;
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        _timer.Stop();
        if (saveCurrent)
        {
            _fileNotice = "正在保存本局进度…";
            _fileWarning = false;
        }
        Invalidate();
        _ = FinishCloseAsync(saveCurrent);
    }

    private async Task FinishCloseAsync(bool saveCurrent)
    {
        await Task.Yield();
        var scoreFlush = _scores.NeedsFlush
            ? Task.WhenAny(_scores.FlushAsync(), Task.Delay(400))
            : Task.CompletedTask;
        string? notice = saveCurrent ? await Task.Run(() => _progress.Save(_live)) :
            _hasSavedProgress ? await Task.Run(_progress.Clear) : null;
        await scoreFlush;
        if (IsDisposed) return;
        if (notice is not null && MessageBox.Show(this, $"{notice}\n\n仍要退出吗？", "进度存档",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            _closing = false;
            _fileNotice = notice;
            _fileWarning = true;
            SetPaused(true);
            ResetControls();
            _timer.Start();
            Invalidate();
            return;
        }
        _allowExit = true;
        Close();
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
