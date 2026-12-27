using Wpf.Ui.Controls;

namespace Optimizer.App.Services;

/// <summary>
/// Collects what the runner reports while a command runs several changes (an import, Apply again), for one line at its
/// end. The result bar shows one message: a closing line of the command's own took the place of a failure at once.
/// </summary>
internal sealed class ReportedResults : IDisposable
{
    private readonly ChangeRunner _runner;
    private readonly List<ResultMessage> _messages = [];

    public ReportedResults(ChangeRunner runner)
    {
        _runner = runner;
        runner.Status += OnStatus;
        runner.Changed += OnChanged;
    }

    /// <summary>Something was written meanwhile: the result bar offers the way to the Changes page.</summary>
    public bool Changed { get; private set; }

    /// <summary>The command's own part of the line, after what was reported so far.</summary>
    public void Add(string text, InfoBarSeverity severity = InfoBarSeverity.Informational) => _messages.Add(new ResultMessage(text, severity));

    /// <summary>What was reported so far stands somewhere else already (the Overview's result card).</summary>
    public void Clear() => _messages.Clear();

    /// <summary>Every message in order, with the severity of the worst; null when there is none.</summary>
    public ResultMessage? Line => _messages.Count == 0 ? null
        : new ResultMessage(string.Join(" ", _messages.Select((m, i) => i < _messages.Count - 1 ? Sentence(m.Text) : m.Text)), _messages.Max(m => m.Severity));

    /// <summary>"Applied: Game Mode" has no full stop of its own: with another message after it, it gets one.</summary>
    internal static string Sentence(string text) => text.TrimEnd() is { Length: > 0 } t && !".!?:".Contains(t[^1]) ? t + "." : text;

    /// <summary>What a sheet over the window said was read there.</summary>
    private void OnStatus(object? sender, ResultMessage message)
    {
        if (!message.InSheet) _messages.Add(message);
    }

    private void OnChanged(object? sender, Optimizer.Core.Tweaks.TweakDefinition? tweak) => Changed = true;

    public void Dispose()
    {
        _runner.Status -= OnStatus;
        _runner.Changed -= OnChanged;
    }
}
