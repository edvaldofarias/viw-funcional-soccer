using Viw.Domain.Common;

namespace Viw.Domain.Competition;

/// <summary>Avaliação de um jogador por uma conta do portal.</summary>
public sealed class PlayerRating : Entity
{
    public Guid PlayerId { get; set; }
    public string Voter { get; set; } = string.Empty;
    public int Group { get; set; }
    public int Skill { get; set; }
    public int Pressure { get; set; }
    public int Effort { get; set; }
    public int FairPlay { get; set; }
    public int Vision { get; set; }
}
