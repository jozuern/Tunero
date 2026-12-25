namespace Optimizer.Core.Findings;

/// <summary>How one check came out, in the words the Overview counts and filters by.</summary>
public enum CheckResult
{
    Problem,
    Note,

    /// <summary>A part it needs has not answered yet (<see cref="Finding.StillReading"/>): nobody knows yet that it could not be read.</summary>
    Reading,
    Unread,
    Passed,
}

/// <summary>
/// One answer to "does this check count, and as what": the sentence, the bars, the filters and the lists of the Overview
/// all ask here, so they cannot count differently.
/// </summary>
public static class CheckResults
{
    /// <summary>
    /// Null: not counted. Game access has a place of its own, and a check that is not for this hardware checked nothing. A
    /// note whose page says that there is nothing to do is passed: it is good to know and nothing to look at. One crash or
    /// power cut stays a note: nobody can fix it any more, but it happened.
    /// </summary>
    public static CheckResult? Of(Finding f, FindingGuide guide) => f switch
    {
        { Kind: FindingKind.GameAccess } or { Status: FindingStatus.Unsupported } => null,
        { Status: FindingStatus.Problem } => CheckResult.Problem,
        { Status: FindingStatus.Unknown } => f.StillReading ? CheckResult.Reading : CheckResult.Unread,
        { Status: FindingStatus.Ok } => CheckResult.Passed,
        _ => f.Id != Checks.UnexpectedRestartCheck.Id && guide.HasNoSteps(f.Id, f.Variant) ? CheckResult.Passed : CheckResult.Note,
    };
}
