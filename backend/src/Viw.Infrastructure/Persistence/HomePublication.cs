using Viw.Domain.Common;
using Viw.Domain.Competition;

namespace Viw.Infrastructure.Persistence;

internal sealed class HomePublication : Entity
{
    public byte Slot { get; private set; } = 1;
    public string ContentJson { get; set; } = "";
    public List<HomeInstructor> Teachers { get; } = [];
}

internal sealed class HomeInstructor
{
    public Guid PublicationId { get; set; }
    public Guid CoachId { get; set; }
    public Coach Coach { get; set; } = null!;
    public int Position { get; set; }
    public string Role { get; set; } = "";
    public string Bio { get; set; } = "";
    public Guid? PhotoId { get; set; }
}

internal sealed class HomePhoto
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public byte[] Jpeg { get; init; } = [];
    public bool Visible { get; set; }
}
