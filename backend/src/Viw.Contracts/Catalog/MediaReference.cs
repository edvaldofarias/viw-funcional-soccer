namespace Viw.Contracts.Catalog;

/// <summary>Identifica uma imagem pública sem aceitar caminhos do armazenamento.</summary>
/// <param name="Kind">players, sourceplayers, teams, editions ou trophies.</param>
/// <param name="Id">Identificador da entidade.</param>
/// <param name="EditionId">Edição da foto histórica de um jogador.</param>
/// <param name="Cover">Solicita a capa em vez do escudo da edição.</param>
public sealed record MediaReference(string Kind, Guid Id, Guid? EditionId = null, bool Cover = false)
{
    /// <summary>Referência fixa da imagem da Bola de Ouro.</summary>
    public static readonly MediaReference GoldenBall = new("trophies", new Guid("79000000-0000-0000-0000-000000000002"));
    /// <summary>Referência fixa da imagem da Luva de Ouro.</summary>
    public static readonly MediaReference GoldenGlove = new("trophies", new Guid("79000000-0000-0000-0000-000000000007"));
}
