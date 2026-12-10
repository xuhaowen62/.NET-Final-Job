using ClassTetris.Core;

namespace ClassTetris.App;

internal sealed class ScoreSession
{
    private readonly HighScoreStore _store;
    private Task<HighScoreResult>? _work;
    private long _sessionBest, _diskBest, _retryAt;
    private string? _notice;

    public ScoreSession(HighScoreStore store)
    {
        _store = store;
        _work = Task.Run(store.Load);
    }

    public (long Best, string? Notice) Display => (Math.Max(_sessionBest, _diskBest), _notice);
    public bool NeedsFlush => _sessionBest > _diskBest;

    public void Observe(long score) => _sessionBest = Math.Max(_sessionBest, score);

    public bool Poll(long now)
    {
        var before = Display;
        AcceptResult();
        if (_work is null && NeedsFlush && now >= _retryAt)
        {
            _work = SaveAsync(_sessionBest);
            _retryAt = now + 3000;
        }
        return before != Display;
    }

    public async Task FlushAsync()
    {
        if (_work is not null) await _work;
        AcceptResult();
        if (NeedsFlush) await SaveAsync(_sessionBest);
    }

    private Task<HighScoreResult> SaveAsync(long score) => Task.Run(() => _store.Save(score));

    private void AcceptResult()
    {
        if (_work is not { IsCompleted: true }) return;
        var result = _work.GetAwaiter().GetResult();
        _work = null;
        _notice = result.Notice;
        if (_notice is null) _diskBest = Math.Max(_diskBest, result.Score);
    }
}
