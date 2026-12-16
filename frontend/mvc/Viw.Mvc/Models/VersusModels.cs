using Viw.Contracts.Catalog;

namespace Viw.Mvc.Models;

public sealed record VersusOption(string Id, string Name);
public sealed record VersusRow(string Label, long?[] Values, bool LowerIsBetter)
{
    public long? Best => LowerIsBetter ? Values.Min() : Values.Max();
    public VersusMetric Pair => new(Label, Values[0]?.ToString() ?? "—", Values[1]?.ToString() ?? "—", LowerIsBetter);
}
public sealed record VersusMetric(string Label, string Left, string Right, bool LowerIsBetter = false)
{
    public int? Advantage
    {
        get
        {
            if (!long.TryParse(Left, out var left) || !long.TryParse(Right, out var right)) return null;
            return (LowerIsBetter ? right.CompareTo(left) : left.CompareTo(right));
        }
    }
}
public sealed record VersusSide(string Name, string Subtitle, string AvatarKind, Guid Id, Guid? EditionId);
public sealed record VersusSharedPlayer(PlayerResponse Player, IReadOnlyList<VersusSide> Teams);
public sealed record VersusSharedTeam(EditionResponse Edition, TeamResponse Team, IReadOnlyList<PlayerResponse> Players);
public sealed record VersusMatch(EditionResponse Edition, MatchResponse Match, bool Incomplete, Guid FirstTeamId,
    IReadOnlyList<MatchPlayerResponse> Sheet);
public sealed record VersusMatchEvents(string TeamName, IReadOnlyList<MatchPlayerResponse> Players);
public sealed record VersusPage(string Type, IReadOnlyList<VersusOption> Options, IReadOnlyList<string?> Selection,
    string? Error, IReadOnlyList<VersusSide> Sides, IReadOnlyList<VersusRow> Metrics,
    IReadOnlyList<VersusMatch> Matches, IReadOnlyList<VersusMetric> DirectMetrics, string? MatchNote,
    IReadOnlyList<VersusSharedPlayer> SharedPlayers, IReadOnlyList<VersusSharedTeam> SharedTeams)
{
    public const int MaxSides = 8;
}
