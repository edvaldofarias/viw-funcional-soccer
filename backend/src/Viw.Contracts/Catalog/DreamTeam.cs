namespace Viw.Contracts.Catalog;

/// <summary>Pesos por ocorrência, incluindo descontos por cartão.</summary>
public sealed record DreamTeamWeights(int Goal, int Yellow, int Red, int FirstWin, int KnockoutWin,
    int Title, int RunnerUp, int Third, int Award);

/// <summary>Totais da carreira e pontuação do jogador selecionado.</summary>
public sealed record DreamTeamPlayer(PlayerResponse Player, bool Goalkeeper, long Goals, long YellowCards,
    long RedCards, int FirstWins, int KnockoutWins, PlayerPodiumResponse Podium, int Awards, long Points);

/// <summary>Seleções históricas em ordem de classificação: ouro, prata e bronze.</summary>
public sealed record DreamTeamResponse(DreamTeamWeights Weights, IReadOnlyList<IReadOnlyList<DreamTeamPlayer>> Teams);
