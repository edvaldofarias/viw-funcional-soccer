namespace Viw.WebApi.Admin;

/// <summary>Evento pseudonimizado, sem IP, query string ou credenciais.</summary>
public sealed class Visit
{
    /// <summary>Chave sequencial do evento.</summary>
    public long Id { get; set; }
    /// <summary>Instante UTC definido pelo servidor.</summary>
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Identificador aleatório independente da autenticação.</summary>
    public Guid Visitor { get; set; }
    /// <summary>Conta autenticada, quando houver.</summary>
    public Guid? UserId { get; set; }
    /// <summary>Portal, Admin ou resultado do login.</summary>
    public required string Event { get; set; }
    /// <summary>Caminho sem parâmetros.</summary>
    public required string Path { get; set; }
    /// <summary>Termo opcional de pesquisa pública, sem os demais parâmetros da URL.</summary>
    public string? SearchTerm { get; set; }
    /// <summary>Tipo, sistema e navegador estimados.</summary>
    public required string Device { get; set; }
    /// <summary>Localidade declarada pela borda, quando disponível.</summary>
    public string? Location { get; set; }
}
