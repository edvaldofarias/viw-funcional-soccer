using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Viw.Contracts.Catalog;
using Viw.Infrastructure.Persistence;

namespace Viw.Infrastructure.Admin;

public sealed partial class AdminService
{
    private IQueryable<HomePublication> Publications =>
        db.Set<HomePublication>().Include(x => x.Teachers).ThenInclude(x => x.Coach);

    private static HomeContent ReadHome(HomePublication? row)
    {
        if (row is null) return HomeContent.Default;
        var content = JsonSerializer.Deserialize<HomeContent>(row.ContentJson)
            ?? throw new InvalidDataException("Conteúdo da Home inválido.");
        return content with
        {
            Teachers = row.Teachers.OrderBy(x => x.Position)
                .Select(x => new HomeTeacher(x.CoachId, x.Coach.DisplayName, x.Role, x.Bio, x.PhotoId)).ToArray()
        };
    }

    private static bool Visible(HomeContent home, string key) =>
        home.Enabled && home.Sections.Any(x => x.Key == key && x.Enabled);

    private static RaioXSettings Settings(HomePublication? row) =>
        new(ReadHome(row).RaioXEnabled, row is null ? "" : Version(row));

    public async Task<RaioXSettings> RaioXSettingsAsync(CancellationToken ct) =>
        Settings(await db.Set<HomePublication>().AsNoTracking().SingleOrDefaultAsync(ct));

    public async Task<RaioXSettings> SaveRaioXSettingsAsync(RaioXSettings settings, string actor, CancellationToken ct)
    {
        var row = await db.Set<HomePublication>().SingleOrDefaultAsync(ct);
        var before = Settings(row);
        if (before.Version != settings.Version)
            throw new AdminRuleException("A publicação foi alterada. Recarregue antes de salvar.", 409);
        if (before.Enabled == settings.Enabled) return before;

        var content = ReadHome(row) with { RaioXEnabled = settings.Enabled };
        row ??= db.Add(new HomePublication()).Entity;
        row.ContentJson = JsonSerializer.Serialize(content);
        Audit(row, new RaioXVisibility(before.Enabled), actor, "Alteração da exibição do RAIO-X",
            new RaioXVisibility(settings.Enabled));
        await db.SaveChangesAsync(ct);
        return new(settings.Enabled, Version(row));
    }

    public async Task<HomeContent> HomeAsync(bool publishedOnly, CancellationToken ct)
    {
        var home = ReadHome(await Publications.AsNoTracking().SingleOrDefaultAsync(ct));
        if (!publishedOnly) return home;
        var contact = Visible(home, "whatsapp");
        return home with
        {
            Instagram = home.Enabled ? home.Instagram : "",
            Phone = contact ? home.Phone : "",
            Message = contact ? home.Message : "",
            Units = Visible(home, "locations") ? home.Units : [],
            Teachers = Visible(home, "coaches") ? home.Teachers : [],
            Sections = home.Sections.Select(x => home.Enabled && x.Enabled
                ? x with { Cards = x.Cards.Where(c => c.Enabled).ToArray() }
                : new HomeSection(x.Key, false, "", "", "", "", "", [])).ToArray()
        };
    }

    public Task<byte[]?> HomePhotoAsync(Guid id, bool publishedOnly, CancellationToken ct) =>
        db.Set<HomePhoto>().Where(x => x.Id == id && (!publishedOnly || x.Visible))
            .Select(x => x.Jpeg).SingleOrDefaultAsync(ct);

    public async Task<HomeContent> SaveHomeAsync(HomeContent content, string actor, CancellationToken ct)
    {
        ValidateHome(content);
        var row = await Publications.SingleOrDefaultAsync(ct);
        var before = ReadHome(row);
        if (before.Version != content.Version)
            throw new AdminRuleException("A Home foi modificada. Recarregue antes de publicar.", 409);

        var ids = content.Teachers.Select(x => x.CoachId).ToArray();
        var coaches = await db.CoachRecords.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (coaches.Count != ids.Length)
            throw new AdminRuleException("Selecione técnicos cadastrados, sem repetir o mesmo professor.");

        // Carrega apenas referências. A edição de textos não precisa reler os JPEGs.
        var previous = before.Units.Select(x => x.PhotoId).Concat(before.Teachers.Select(x => x.PhotoId))
            .OfType<Guid>().ToHashSet();
        Guid? Photo(Guid? id, string? upload, bool teacher)
        {
            var visible = Visible(content, teacher ? "coaches" : "locations");
            if (upload is not null)
            {
                var photo = new HomePhoto { Jpeg = DecodePhoto(upload, teacher ? (480, 480) : (960, 360)), Visible = visible };
                db.Add(photo);
                return photo.Id;
            }
            if (id is null) return null;
            if (!previous.Remove(id.Value)) throw new AdminRuleException("Foto inexistente ou repetida.");
            var existing = db.Set<HomePhoto>().Local.FindEntry(id.Value)?.Entity
                ?? db.Attach(new HomePhoto { Id = id.Value }).Entity;
            existing.Visible = visible;
            db.Entry(existing).Property(x => x.Visible).IsModified = true;
            return id;
        }

        var saved = content with
        {
            RaioXEnabled = before.RaioXEnabled,
            Version = Guid.NewGuid(),
            Units = content.Units.Select(x => x with { PhotoId = Photo(x.PhotoId, x.Photo, false), Photo = null }).ToArray(),
            Teachers = content.Teachers.Select(x => x with
            {
                Name = coaches[x.CoachId].DisplayName, PhotoId = Photo(x.PhotoId, x.Photo, true), Photo = null
            }).ToArray()
        };
        if (row is null) row = db.Add(new HomePublication()).Entity;
        row.ContentJson = JsonSerializer.Serialize(saved with { Teachers = [] });
        foreach (var old in row.Teachers.Where(t => !coaches.ContainsKey(t.CoachId)).ToArray())
            db.Remove(old);
        for (var i = 0; i < saved.Teachers.Length; i++)
        {
            var teacher = saved.Teachers[i];
            var entry = row.Teachers.SingleOrDefault(x => x.CoachId == teacher.CoachId);
            if (entry is null)
            {
                entry = new HomeInstructor { CoachId = teacher.CoachId, Coach = coaches[teacher.CoachId] };
                row.Teachers.Add(entry);
            }
            entry.Position = i;
            entry.Role = teacher.Role;
            entry.Bio = teacher.Bio;
            entry.PhotoId = teacher.PhotoId;
        }
        foreach (var id in previous)
            db.Remove(db.Set<HomePhoto>().Local.FindEntry(id)?.Entity ?? new HomePhoto { Id = id });
        Audit(row, before, actor, "Publicação da Home", saved);
        await db.SaveChangesAsync(ct);
        return saved;
    }

    private static byte[] DecodePhoto(string upload, (int Width, int Height)? dimensions = null)
    {
        var bytes = new byte[300_000];
        if (upload.Length > 400_000 || !Convert.TryFromBase64String(upload, bytes, out var size) || size == 0)
            throw new AdminRuleException("Envie uma foto JPEG de até 300 KB.");
        using var data = SKData.CreateCopy(bytes.AsSpan(0, size));
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != SKEncodedImageFormat.Jpeg ||
            codec.Info.Width > 2048 || codec.Info.Height > 2048 ||
            (dimensions is { } expected && (codec.Info.Width, codec.Info.Height) != expected))
            throw new AdminRuleException("Confira o formato JPEG e o enquadramento da foto.");
        using var bitmap = new SKBitmap(codec.Info);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new AdminRuleException("Não foi possível ler a foto completa.");
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        return jpeg.ToArray();
    }

    private static void ValidateHome(HomeContent home)
    {
        static bool Text(string? value, int max = 200) => value is not null && value.Length <= max;
        static bool Required(string? value, int max = 200) => Text(value, max) && !string.IsNullOrWhiteSpace(value);
        static bool SafeUrl(string url) => !url.Any(char.IsControl) && !url.Contains('\\') &&
            (url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal) ||
             Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0);

        if (!Required(home.Instagram, 30) || !Regex.IsMatch(home.Instagram, @"\A[a-zA-Z0-9_.]+\z"))
            throw new AdminRuleException("Informe o perfil do Instagram sem @.");
        if (!Text(home.Message, 500) || !Text(home.Phone, 15) ||
            (home.Phone == "" ? home.Message != "" : !Regex.IsMatch(home.Phone, @"\A[1-9][0-9]{7,14}\z")))
            throw new AdminRuleException("Informe o WhatsApp com DDI e apenas números para usar uma mensagem personalizada.");
        if (home.Sections is null || !home.Sections.Select(x => x?.Key).SequenceEqual(HomeContent.Default.Sections.Select(x => x.Key)))
            throw new AdminRuleException("Confira as seções da Home e sua ordem.");
        foreach (var s in home.Sections)
        {
            if (!Text(s.Label) || !Text(s.Title) || !Text(s.Highlight) || !Text(s.Description, 1000) ||
                !Text(s.Action) || s.Cards is not { Length: <= 20 } ||
                s.Cards.Any(c => c is null || !Text(c.Label) || !Text(c.Title) || !Text(c.Highlight) ||
                    !Text(c.Description, 1000) || !Text(c.Action) || !Text(c.Url, 1000) ||
                    s.Key == "explore" && !SafeUrl(c.Url)))
                throw new AdminRuleException("Confira os textos e cartões. Use links locais ou HTTPS.");
        }
        if (home.Units is not { Length: <= 50 } || home.Units.Any(x => x is null || !Required(x.Name) ||
            !Required(x.City) || !Required(x.State, 2) || !Regex.IsMatch(x.State, @"\A[A-Za-z]{2}\z") ||
            !Required(x.Street) || !Required(x.PostalCode) || !Required(x.Schedule, 2000)))
            throw new AdminRuleException("Confira nome, endereço, UF e horários de cada unidade (até 50).");
        if (home.Teachers is not { Length: <= 50 } || home.Teachers.Any(x => x is null ||
            x.CoachId == Guid.Empty || !Required(x.Role) || !Text(x.Bio, 1000)))
            throw new AdminRuleException("Confira o técnico, a função e a descrição de cada professor (até 50).");
    }
}
