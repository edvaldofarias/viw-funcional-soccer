using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Viw.Contracts.Catalog;

/// <summary>Uma avaliação completa. Zero é uma nota explícita, não a ausência de voto.</summary>
public sealed record PlayerScores(
    [property: JsonRequired] [Range(0, 5)] int Group,
    [property: JsonRequired] [Range(0, 5)] int Skill,
    [property: JsonRequired] [Range(0, 5)] int Pressure,
    [property: JsonRequired] [Range(0, 5)] int Effort,
    [property: JsonRequired] [Range(0, 5)] int FairPlay,
    [property: JsonRequired] [Range(0, 5)] int Vision);

/// <summary>Médias da comunidade e, quando disponível, o voto da própria conta.</summary>
public sealed record RatingSummary(int Count, double Group, double Skill, double Pressure,
    double Effort, double FairPlay, double Vision, PlayerScores? Mine);
