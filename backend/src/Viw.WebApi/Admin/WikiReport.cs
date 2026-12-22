using System.ComponentModel.DataAnnotations;

namespace Viw.WebApi.Admin;

internal sealed class WikiReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlayerId { get; set; }
    [MaxLength(300)] public required string PlayerName { get; set; }
    [MaxLength(300)] public required string Slug { get; set; }
    [MaxLength(60)] public required string Category { get; set; }
    [MaxLength(200)] public string? Edition { get; set; }
    [MaxLength(500)] public string? MissingTeams { get; set; }
    [MaxLength(500)] public string? IncorrectTeams { get; set; }
    [MaxLength(300)] public string? RelatedPlayer { get; set; }
    [MaxLength(4000)] public required string Details { get; set; }
    [MaxLength(1000)] public string? Evidence { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(10), ConcurrencyCheck] public string Status { get; set; } = "Enviado";
    public DateTime? ReadAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    [MaxLength(3000)] public string? Resolution { get; set; }
    [MaxLength(256)] public string? FinishedBy { get; set; }
}
