using System.ComponentModel.DataAnnotations;

namespace Viw.Contracts.Catalog;

/// <summary>Relato público para revisão manual de um perfil da Wiki.</summary>
public sealed class WikiReportRequest
{
    /// <summary>Opções comuns ao formulário e à API.</summary>
    public static IReadOnlyList<string> Categories { get; } = [
        "União incorreta de jogadores", "Equipe ausente", "Equipe incorreta",
        "Perfis duplicados", "Nome ou foto", "Posição ou estatísticas", "Outro erro"
    ];

    /// <summary>Tipo principal do erro.</summary>
    [Required(ErrorMessage = "Selecione o tipo de erro."), StringLength(60)]
    public string Category { get; set; } = "";
    /// <summary>Campeonatos e períodos envolvidos.</summary>
    [StringLength(200)] public string? Edition { get; set; }
    /// <summary>Equipes que faltam no perfil.</summary>
    [StringLength(500)] public string? MissingTeams { get; set; }
    /// <summary>Equipes atribuídas por engano.</summary>
    [StringLength(500)] public string? IncorrectTeams { get; set; }
    /// <summary>Outra identidade envolvida.</summary>
    [StringLength(300)] public string? RelatedPlayer { get; set; }
    /// <summary>Descrição e correção sugerida.</summary>
    [Required(ErrorMessage = "Descreva o erro e a correção sugerida."), StringLength(4000)]
    public string Details { get; set; } = "";
    /// <summary>Referências públicas para conferência.</summary>
    [StringLength(1000)] public string? Evidence { get; set; }
}
