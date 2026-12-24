namespace Viw.Contracts.Catalog;

/// <summary>Disponibilidade pública do menu e das páginas do RAIO-X.</summary>
public sealed record RaioXVisibility(bool Enabled);

/// <summary>Dois rankings independentes de até dez jogadores: gols marcados e jogos como goleiro.</summary>
public sealed record RaioXRankingResponse(IReadOnlyList<PlayerResultsRankingResponse> Scorers,
    IReadOnlyList<GoalkeeperRankingResponse> Goalkeepers);

/// <summary>Trajetória e marcas de um jogador com base nas súmulas de partidas encerradas.</summary>
/// <param name="Player">Identidade canônica ou cadastro de origem sem vínculo.</param>
/// <param name="Results">Jogos confirmados e resultados com placar conhecido, sem pênaltis de desempate.</param>
/// <param name="Goals">Gols registrados na súmula.</param>
/// <param name="HatTricks">Partidas com três ou mais gols deste jogador.</param>
/// <param name="MostGoalsInAGame">Maior número de gols do jogador em uma partida.</param>
/// <param name="UnbeatenStreak">Jogos consecutivos sem derrota, com pelo menos uma vitória; null quando as datas não permitem ordenar os jogos.</param>
/// <param name="Goalkeeping">Recorte das edições como goleiro; null quando não há presença confirmada nessa função.</param>
/// <param name="Editions">Edições com inscrição ou súmula.</param>
/// <param name="Teammates">Até cinco companheiros por jogos com presenças confirmadas.</param>
/// <param name="Opponents">Até cinco adversários por jogos com presenças confirmadas.</param>
/// <param name="GoalkeepersFaced">Gols contra equipes com um único goleiro possível identificado e com presença confirmada.</param>
/// <param name="ScorersFaced">Gols de adversários nos jogos com este goleiro como único possível identificado e com presença confirmada.</param>
/// <param name="HasPartialSheets">Indica registro em súmula incompleta ou desatualizada.</param>
public sealed record RaioXProfileResponse(PlayerResponse Player, PlayerResultsResponse Results, long Goals,
    int HatTricks, int MostGoalsInAGame, int? UnbeatenStreak, RaioXGoalkeepingResponse? Goalkeeping,
    IReadOnlyList<RaioXEditionResponse> Editions, IReadOnlyList<RaioXPeerResponse> Teammates,
    IReadOnlyList<RaioXPeerResponse> Opponents, IReadOnlyList<RaioXPeerResponse> GoalkeepersFaced,
    IReadOnlyList<RaioXPeerResponse> ScorersFaced, bool HasPartialSheets);

/// <summary>Resultados da equipe nas partidas com presença confirmada como goleiro, sem atribuição por minuto.</summary>
public sealed record RaioXGoalkeepingResponse(long Played, int ScoredGames, int CleanSheets,
    long GoalsAgainst, int? CleanSheetStreak, long Goals);

/// <summary>Edição com inscrição ou súmula e seus totais registrados de jogos e gols.</summary>
public sealed record RaioXEditionResponse(EditionResponse Edition, int Played, long Goals,
    long YellowCards = 0, long RedCards = 0, int? FinalPosition = null);

/// <summary>Companheiro, adversário ou confronto por gols; edição informada para cadastros sem vínculo.</summary>
public sealed record RaioXPeerResponse(PlayerResponse Player, EditionResponse? Edition, long Total);
