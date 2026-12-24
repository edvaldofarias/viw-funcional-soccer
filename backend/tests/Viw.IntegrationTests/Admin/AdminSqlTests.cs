using Microsoft.EntityFrameworkCore;
using Viw.Application.Admin;
using Viw.Contracts.Admin;
using Viw.Contracts.Catalog;
using SkiaSharp;
using Viw.Domain.Competition;
using Viw.Infrastructure.Admin;
using Viw.Infrastructure.Queries;
using Viw.IntegrationTests.Support;

namespace Viw.IntegrationTests.Admin;

public sealed class AdminSqlTests
{
    [SqlServerFact]
    public async Task Raio_X_visibility_survives_home_publication_and_does_not_publish_the_home()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var service = new AdminService(db);
        var original = await service.HomeAsync(false, default);
        var initial = await service.RaioXSettingsAsync(default);
        initial.Enabled.ShouldBeTrue();
        var hidden = await service.SaveRaioXSettingsAsync(initial with { Enabled = false }, "admin", default);
        db.ChangeTracker.Clear();
        (await service.HomeAsync(true, default)).Version.ShouldBe(Guid.Empty);
        (await service.RaioXSettingsAsync(default)).ShouldBe(hidden);
        var published = await service.SaveHomeAsync(original with { Instagram = "teste" }, "admin", default);
        published.RaioXEnabled.ShouldBeFalse();
        var conflict = await Should.ThrowAsync<AdminRuleException>(() =>
            service.SaveRaioXSettingsAsync(hidden with { Enabled = true }, "admin", default));
        conflict.Status.ShouldBe(409);
        var current = await service.RaioXSettingsAsync(default);
        await service.SaveRaioXSettingsAsync(current with { Enabled = true }, "admin", default);
        db.ChangeTracker.Clear();
        var home = await service.HomeAsync(true, default);
        home.RaioXEnabled.ShouldBeTrue();
        home.Instagram.ShouldBe("teste");
        home.Version.ShouldBe(published.Version);
        (await db.AuditEntryRecords.CountAsync(x => x.Reason.Contains("RAIO-X"))).ShouldBe(2);
    }

    [SqlServerFact]
    public async Task Selection_edits_existing_draft_and_publishes_one_photo_for_multiple_goalkeepers()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        var second = new SourcePlayer { EditionId = d.Edition.Id, Provider = "fixture", ExternalId = "b", OriginalName = "B" };
        var definition = await db.AwardDefinitionRecords.SingleAsync(x => x.Code == "selection-championship");
        var draft = new AwardGrant { EditionId = d.Edition.Id, AwardDefinitionId = definition.Id,
            SourcePlayerId = d.SourcePlayer.Id, Position = "Goleiro" };
        db.AddRange(second, draft);
        await db.SaveChangesAsync();
        var service = new AdminService(db);
        using var bitmap = new SKBitmap(716, 1273);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 85);
        var command = new SelectionCommand("Draft", [new(d.SourcePlayer.Id, "Goleiro"), new(second.Id, "Goleiro")],
            new() { [draft.Id] = Convert.ToBase64String(draft.RowVersion) }, null, Convert.ToBase64String(jpeg.ToArray()), false);
        await service.SaveSelectionAsync(d.Edition.Id, command, "editor", default);
        db.ChangeTracker.Clear();
        var rows = (await service.AwardsAsync(d.Edition.Id, 1, default)).Items;
        rows.Count.ShouldBe(2);
        rows.Any(x => x.Id == draft.Id).ShouldBeTrue();
        var photoId = rows.Select(x => x.SelectionPhotoId).Distinct().Single()!.Value;
        (await service.SelectionPhotoAsync(photoId, false, default)).ShouldNotBeNull();
        (await service.SelectionPhotoAsync(photoId, true, default)).ShouldBeNull();
        var conflict = await Should.ThrowAsync<AdminRuleException>(() => service.SaveSelectionAsync(d.Edition.Id, command, "editor", default));
        conflict.Status.ShouldBe(409);
        var confirmed = command with { Status = "Confirmed", Versions = rows.ToDictionary(x => x.Id, x => x.Version),
            PreviousPhotoId = photoId, Photo = null };
        await service.SaveSelectionAsync(d.Edition.Id, confirmed, "editor", default);
        var awards = await new Viw.Infrastructure.Queries.ViwQueries(db).AwardsAsync(d.Edition.Slug, new PageRequest(), default);
        awards!.Items.Count(x => x.SelectionPhotoId == photoId && x.Position == "Goleiro").ShouldBe(2);
        (await service.SelectionPhotoAsync(photoId, true, default)).ShouldNotBeNull();
        var current = (await service.AwardsAsync(d.Edition.Id, 1, default)).Items;
        await service.SaveSelectionAsync(d.Edition.Id, confirmed with { Status = "Revoked", Members = [],
            Versions = current.ToDictionary(x => x.Id, x => x.Version) }, "editor", default);
        (await service.SelectionPhotoAsync(photoId, false, default)).ShouldBeNull();
        (await db.AwardGrantRecords.CountAsync(x => x.ConfirmedAt != null)).ShouldBe(0);
    }

    [SqlServerFact]
    public async Task Selection_rejects_foreign_or_duplicate_players_without_partial_awards()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        var foreign = new SourcePlayer { EditionId = d.OtherEdition.Id, Provider = "fixture", ExternalId = "b", OriginalName = "B" };
        db.Add(foreign);
        await db.SaveChangesAsync();
        var service = new AdminService(db);
        foreach (var id in new[] { foreign.Id, d.SourcePlayer.Id })
        {
            var command = new SelectionCommand("Confirmed", [new(d.SourcePlayer.Id, "Goleiro"), new(id, "Atacante")], new(), null, null, false);
            await Should.ThrowAsync<AdminRuleException>(() => service.SaveSelectionAsync(d.Edition.Id, command, "editor", default));
        }
        (await db.AwardGrantRecords.CountAsync()).ShouldBe(0);
        (await db.AuditEntryRecords.CountAsync()).ShouldBe(0);
    }

    [SqlServerFact]
    public async Task Home_publishes_current_coach_name_and_limits_access_to_visible_photos()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var coach = new Coach { DisplayName = "Ana", Slug = "ana" };
        db.Add(coach);
        await db.SaveChangesAsync();
        var service = new AdminService(db);
        var original = await service.HomeAsync(false, default);
        using var bitmap = new SKBitmap(480, 480);
        using var image = bitmap.Encode(SKEncodedImageFormat.Jpeg, 85);
        var teacher = new HomeTeacher(coach.Id, "Ignorado", "Professora", "Fundamentos", Photo: Convert.ToBase64String(image.ToArray()));
        var saved = await service.SaveHomeAsync(original with { Teachers = [teacher], Phone = "5511999999999", Message = "Olá!" }, "admin", default);
        var id = saved.Teachers.Single().PhotoId!.Value;
        saved.Teachers.Single().Photo.ShouldBeNull();
        coach.DisplayName = "Ana Lima";
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        (await service.HomeAsync(true, default)).Teachers.Single().Name.ShouldBe("Ana Lima");
        (await service.HomePhotoAsync(id, true, default)).ShouldNotBeNull();
        var stale = await Should.ThrowAsync<AdminRuleException>(() => service.SaveHomeAsync(original, "admin", default));
        stale.Status.ShouldBe(409);

        var hidden = await service.SaveHomeAsync(saved with
        {
            Sections = saved.Sections.Select(s => s.Key is "coaches" or "whatsapp" ? s with { Enabled = false } : s).ToArray()
        }, "admin", default);
        db.ChangeTracker.Clear();
        var visible = await service.HomeAsync(true, default);
        visible.Teachers.ShouldBeEmpty();
        visible.Phone.ShouldBeEmpty();
        visible.Message.ShouldBeEmpty();
        visible.Units.ShouldNotBeEmpty();
        (await service.HomePhotoAsync(id, true, default)).ShouldBeNull();
        (await service.HomePhotoAsync(id, false, default)).ShouldNotBeNull();
        await service.SaveHomeAsync(hidden with { Enabled = false, Teachers = [] }, "admin", default);
        (await service.HomePhotoAsync(id, false, default)).ShouldBeNull();
        (await service.HomeAsync(true, default)).Units.ShouldBeEmpty();
        (await service.HomeAsync(false, default)).Units.ShouldNotBeEmpty();
        (await db.AuditEntryRecords.CountAsync(x => x.EntityType == "HomePublication")).ShouldBe(3);
    }

    [SqlServerFact]
    public async Task Home_can_add_and_reorder_teachers_after_publication_and_restore_unit_photo()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var first = new Coach { DisplayName = "Pedro", Slug = "pedro" };
        var second = new Coach { DisplayName = "Ana", Slug = "ana" };
        db.AddRange(first, second);
        await db.SaveChangesAsync();
        var service = new AdminService(db);
        var original = HomeContent.Default;
        using var bitmap = new SKBitmap(960, 360);
        using var image = bitmap.Encode(SKEncodedImageFormat.Jpeg, 85);
        var draft = await service.SaveHomeAsync(original with
        {
            Enabled = false,
            Units = [original.Units[0] with { Photo = Convert.ToBase64String(image.ToArray()) }],
            Teachers = [new(first.Id, "", "Professor", "")]
        }, "admin", default);
        db.ChangeTracker.Clear();
        var photo = draft.Units.Single().PhotoId!.Value;
        (await service.HomePhotoAsync(photo, true, default)).ShouldBeNull();
        await service.SaveHomeAsync(draft with
        {
            Enabled = true,
            Teachers = [new(second.Id, "", "Professora", ""), .. draft.Teachers]
        }, "admin", default);
        db.ChangeTracker.Clear();
        var page = await service.HomeAsync(true, default);
        page.Teachers.Select(t => t.Name).ShouldBe(new[] { "Ana", "Pedro" });
        (await service.HomePhotoAsync(photo, true, default)).ShouldNotBeNull();
    }

    [SqlServerFact]
    public async Task Home_rejects_invalid_uploads_links_contacts_and_coach_ids_before_publishing()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var service = new AdminService(database.Context);
        var home = HomeContent.Default;
        var teacher = new HomeTeacher(Guid.NewGuid(), "", "Professor", "");
        foreach (var invalid in new[]
        {
            home with { Phone = "+5511", Message = "Olá" },
            home with { Teachers = [teacher] },
            home with { Units = [home.Units[0] with { Photo = "YWJj" }] },
            home with { Sections = home.Sections.Select(s => s.Key == "explore"
                ? s with { Cards = [s.Cards[0] with { Url = "javascript:alert(1)" }] } : s).ToArray() }
        })
            await Should.ThrowAsync<AdminRuleException>(() => service.SaveHomeAsync(invalid, "admin", default));
        (await service.HomeAsync(false, default)).Version.ShouldBe(Guid.Empty);
    }

    [SqlServerFact]
    public async Task Award_source_search_limits_to_match_teams_before_name_search()
    {
        await using var database=await SqlServerTestDatabase.CreateAsync();
        var db=database.Context;var d=database.Data;var service=new AdminService(db);
        var match=d.CreateMatch();
        var third=TeamEntry.Create(d.Edition.Id,"fixture","third","Third");
        var away=new SourcePlayer {EditionId=d.Edition.Id,Provider="fixture",ExternalId="away",OriginalName="Jorge"};
        var outside=new SourcePlayer {EditionId=d.Edition.Id,Provider="fixture",ExternalId="outside",OriginalName="Jorge"};
        db.AddRange(match,third,away,outside,
            new PlayerRegistration {EditionId=d.Edition.Id,SourcePlayerId=d.SourcePlayer.Id,TeamEntryId=d.Home.Id},
            new PlayerRegistration {EditionId=d.Edition.Id,SourcePlayerId=away.Id,TeamEntryId=d.Away.Id},
            new PlayerRegistration {EditionId=d.Edition.Id,SourcePlayerId=outside.Id,TeamEntryId=third.Id});
        await db.SaveChangesAsync();
        var all=await service.SourcesAsync(d.Edition.Id,null,1,default,matchId:match.Id);
        all.TotalCount.ShouldBe(2);
        all.Items.Select(x=>x.Id).Order().ShouldBe(new[]{d.SourcePlayer.Id,away.Id}.Order());
        var named=await service.SourcesAsync(d.Edition.Id,"Jorge",1,default,matchId:match.Id);
        named.Items.Single().Id.ShouldBe(away.Id);named.TotalCount.ShouldBe(1);
        (await service.SourcesAsync(d.Edition.Id,"Jorge",1,default)).TotalCount.ShouldBe(2);
        var wrongEdition=await Should.ThrowAsync<AdminRuleException>(()=>service.SourcesAsync(d.OtherEdition.Id,null,1,default,matchId:match.Id));
        wrongEdition.Status.ShouldBe(404);
        var missing=await Should.ThrowAsync<AdminRuleException>(()=>service.SourcesAsync(d.Edition.Id,null,1,default,matchId:Guid.NewGuid()));
        missing.Status.ShouldBe(404);
    }
    [SqlServerFact]
    public async Task Player_editor_replaces_a_registration_and_updates_the_profile_atomically()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var d = database.Data;
        var service = new AdminService(db);
        var replacement = new SourcePlayer { EditionId=d.Edition.Id, Provider="fixture", ExternalId="other", OriginalName="Outro" };
        db.Add(replacement);
        await db.SaveChangesAsync();
        var player = await service.SaveIdentityAsync(null, new IdentityCommand { Name="Original", SourceIds=[d.SourcePlayer.Id] }, "editor", default);
        var edit = new PersonCommand { Name="Corrigido", Slug="corrigido", Reason="Correção conferida", Version=player.Version,
            SourceIds=[replacement.Id, d.SourcePlayer.Id] };
        var conflict = await Should.ThrowAsync<AdminRuleException>(() => service.UpdatePersonAsync(false, player.Id, edit, "editor", default));
        conflict.Status.ShouldBe(409);
        (await service.IdentityAsync(player.Id, default)).Player.Name.ShouldBe("Original");
        edit.SourceIds = [replacement.Id];
        await service.UpdatePersonAsync(false, player.Id, edit, "editor", default);
        var result = await service.IdentityAsync(player.Id, default);
        result.Player.Slug.ShouldBe(edit.Slug);
        result.Player.Name.ShouldBe(edit.Name);
        result.Sources.Single().Id.ShouldBe(replacement.Id);
        (await db.PlayerIdentityLinkRecords.SingleAsync(x => x.SourcePlayerId == d.SourcePlayer.Id)).UnlinkedAt.ShouldNotBeNull();
        (await db.PlayerIdentityLinkRecords.SingleAsync(x => x.SourcePlayerId == replacement.Id)).Reason.ShouldBe(edit.Reason);
        var stale = await Should.ThrowAsync<AdminRuleException>(() => service.UpdatePersonAsync(false, player.Id, edit, "editor", default));
        stale.Status.ShouldBe(409);
    }
    [SqlServerFact]
    public async Task Identity_lifecycle_preserves_sources_and_awards_and_enforces_one_per_cup()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db=database.Context; var d=database.Data; var service=new AdminService(db);
        var alias=new SourcePlayer {EditionId=d.OtherEdition.Id,Provider="fixture",ExternalId="alias",OriginalName="Meireles"};
        var duplicate=new SourcePlayer {EditionId=d.Edition.Id,Provider="fixture",ExternalId="other",OriginalName="Felipinho"};
        db.AddRange(alias,duplicate,d.CreateTopScorerAward());await db.SaveChangesAsync();
        var conflict=await Should.ThrowAsync<AdminRuleException>(()=>service.SaveIdentityAsync(null,new IdentityCommand {Name="Felipinho",SourceIds=[d.SourcePlayer.Id,duplicate.Id]},"editor",default));
        conflict.Status.ShouldBe(409);
        var saved=await service.SaveIdentityAsync(null,new IdentityCommand {Name="Felipinho",SourceIds=[d.SourcePlayer.Id,alias.Id]},"editor",default);
        (await service.IdentityAsync(saved.Id,default)).Sources.Count.ShouldBe(2);
        var unlinked=await service.SourcesAsync(d.Edition.Id,null,1,default,unlinkedOnly:true);
        unlinked.TotalCount.ShouldBe(1);unlinked.Items.Single().Id.ShouldBe(duplicate.Id);
        var edited=await service.SaveIdentityAsync(saved.Id,new IdentityCommand {Name="Meireles",SourceIds=[alias.Id],Version=saved.Version},"editor",default);
        (await service.IdentityAsync(saved.Id,default)).Sources.Single().Id.ShouldBe(alias.Id);
        (await service.SourcesAsync(d.Edition.Id,null,1,default,unlinkedOnly:true)).TotalCount.ShouldBe(2);
        await service.DeleteIdentityAsync(edited.Id,edited.Version,"editor",default);
        (await db.SourcePlayerRecords.CountAsync()).ShouldBe(3);
        (await db.AwardGrantRecords.CountAsync()).ShouldBe(1);
        (await db.PlayerIdentityLinkRecords.CountAsync()).ShouldBe(0);
        var single=await service.SaveIdentityAsync(null,new IdentityCommand {Name="Meireles",SourceIds=[alias.Id]},"editor",default);
        (await service.IdentityAsync(single.Id,default)).Sources.Count.ShouldBe(1);
    }
    [SqlServerFact]
    public async Task Manual_goalkeeper_position_is_scoped_and_can_return_to_unspecified()
    {
        await using var database=await SqlServerTestDatabase.CreateAsync();var db=database.Context;var d=database.Data;var service=new AdminService(db);
        var source=await db.SourcePlayerRecords.SingleAsync();
        await service.SetPositionAsync(source.Id,new PositionCommand {Position="Goleiro",Version=Convert.ToBase64String(source.RowVersion)},"editor",default);
        (await service.SourcesAsync(d.Edition.Id,null,1,default,null,true)).Items.Single().Id.ShouldBe(source.Id);
        (await service.SourcesAsync(d.OtherEdition.Id,null,1,default,null,true)).Items.ShouldBeEmpty();
        await service.SetPositionAsync(source.Id,new PositionCommand {Position=null,Version=Convert.ToBase64String(source.RowVersion)},"editor",default);
        (await service.SourcesAsync(d.Edition.Id,null,1,default,null,true)).Items.ShouldBeEmpty();
        (await service.SourcesAsync(d.Edition.Id,null,1,default)).Items.Single().Position.ShouldBeNull();
    }
    [SqlServerFact]
    public async Task Award_player_search_is_scoped_to_active_links_of_selected_edition()
    {
        // Arrange
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context; var d = database.Data;
        db.Add(d.CreateIdentityLink());
        await db.SaveChangesAsync();
        var service = new AdminService(db);
        // Act
        var selected = await service.PeopleAsync(false, null, 1, default, d.Edition.Id);
        var other = await service.PeopleAsync(false, null, 1, default, d.OtherEdition.Id);
        var global = await service.PeopleAsync(false, null, 1, default);
        // Assert
        selected.Items.Single().Id.ShouldBe(d.Player.Id);
        selected.TotalCount.ShouldBe(1);
        other.Items.ShouldBeEmpty();
        global.Items.ShouldContain(x => x.Id == d.OtherPlayer.Id);
        // Act: a closed link must no longer qualify for the edition.
        var link = await db.PlayerIdentityLinkRecords.SingleAsync();
        link.UnlinkedAt = link.LinkedAt.AddMinutes(1);
        link.UnlinkedBy = "editor-test";
        await db.SaveChangesAsync();
        var closed = await service.PeopleAsync(false, null, 1, default, d.Edition.Id);
        // Assert
        closed.Items.ShouldBeEmpty();
    }
    [SqlServerFact]
    public async Task Identity_rejects_cadastros_already_used_by_another_person()
    {
        await using var database=await SqlServerTestDatabase.CreateAsync();var db=database.Context;var d=database.Data;
        db.Add(d.CreateIdentityLink());await db.SaveChangesAsync();
        var service=new AdminService(db);
        var error=await Should.ThrowAsync<AdminRuleException>(()=>service.SaveIdentityAsync(null,new IdentityCommand {Name="Outra pessoa",SourceIds=[d.SourcePlayer.Id]},"editor",default));
        error.Status.ShouldBe(409);
        (await db.PlayerIdentityLinkRecords.SingleAsync(x=>x.UnlinkedAt==null)).PlayerId.ShouldBe(d.Player.Id);
    }
    [SqlServerFact]
    public async Task Stale_person_edit_is_rejected_without_changing_official_name()
    {
        // Arrange
        await using var database=await SqlServerTestDatabase.CreateAsync();var db=database.Context;var player=await db.PlayerRecords.SingleAsync(x=>x.Id==database.Data.Player.Id);var stale=Convert.ToBase64String(player.RowVersion);
        var service=new AdminService(db);
        await service.UpdatePersonAsync(false,player.Id,new PersonCommand {Name="Nome oficial",Slug=player.Slug,Version=stale,Reason="Correção conferida"},"first-editor",default);
        // Act
        var error=await Should.ThrowAsync<AdminRuleException>(()=>service.UpdatePersonAsync(false,player.Id,new PersonCommand {Name="Nome desatualizado",Slug=player.Slug,Version=stale,Reason="Outra correção"},"second-editor",default));
        // Assert
        error.Status.ShouldBe(409);player.DisplayName.ShouldBe("Nome oficial");(await db.AuditEntryRecords.CountAsync()).ShouldBe(1);
    }
    [SqlServerFact]
    public async Task Award_context_cannot_reference_a_match_of_another_edition()
    {
        // Arrange
        await using var database=await SqlServerTestDatabase.CreateAsync();var db=database.Context;var d=database.Data;var game=d.CreateMatch();db.Add(game);await db.SaveChangesAsync();
        var definition=await db.AwardDefinitionRecords.SingleAsync(x=>x.Code=="official-match-mvp");var service=new AdminService(db);
        // Act
        var error=await Should.ThrowAsync<AdminRuleException>(()=>service.SaveAwardAsync(null,new AwardCommand {EditionId=d.OtherEdition.Id,DefinitionId=definition.Id,MatchId=game.Id,SourcePlayerId=d.SourcePlayer.Id,Status="Confirmed"},"editor",default));
        // Assert
        error.Status.ShouldBe(400);(await db.AwardGrantRecords.CountAsync()).ShouldBe(0);(await db.AuditEntryRecords.CountAsync()).ShouldBe(0);
    }
    [SqlServerFact]
    public async Task Top_scorer_recognition_is_automatic_and_not_an_editorial_category()
    {
        // Arrange
        await using var database=await SqlServerTestDatabase.CreateAsync();var db=database.Context;var d=database.Data;var service=new AdminService(db);
        // Act
        var definitions=await service.DefinitionsAsync(default);
        var seeded=await db.AwardDefinitionRecords.SingleAsync(x=>x.Code=="official-top-scorer");
        var error=await Should.ThrowAsync<AdminRuleException>(()=>service.SaveAwardAsync(null,new AwardCommand {EditionId=d.Edition.Id,DefinitionId=seeded.Id,SourcePlayerId=d.SourcePlayer.Id,Status="Confirmed"},"editor",default));
        // Assert
        definitions.ShouldNotContain(x=>x.Code=="official-top-scorer"||x.Code=="top-scorer");
        error.Status.ShouldBe(400);(await db.AwardGrantRecords.CountAsync()).ShouldBe(0);(await db.AuditEntryRecords.CountAsync()).ShouldBe(0);
    }
    [SqlServerFact]
    public async Task Official_award_can_be_confirmed_corrected_and_revoked_with_history()
    {
        // Arrange
        await using var database=await SqlServerTestDatabase.CreateAsync();var db=database.Context;var d=database.Data;db.Add(d.CreateIdentityLink());await db.SaveChangesAsync();var service=new AdminService(db);
        var definition=await db.AwardDefinitionRecords.SingleAsync(x=>x.Code=="official-ballon-dor");
        var command=new AwardCommand {EditionId=d.Edition.Id,DefinitionId=definition.Id,SourcePlayerId=d.SourcePlayer.Id,Status="Confirmed"};
        // Act
        var saved=await service.SaveAwardAsync(null,command,"editor",default);command.Version=saved.Version;command.Status="Revoked";var revoked=await service.SaveAwardAsync(saved.Id,command,"editor",default);
        // Assert
        revoked.Status.ShouldBe("Revoked");(await db.AuditEntryRecords.CountAsync()).ShouldBe(2);(await db.AwardGrantRecords.CountAsync()).ShouldBe(1);
    }

    [SqlServerFact]
    public async Task Best_goalkeeper_is_an_edition_player_award_published_only_when_confirmed()
    {
        await using var database = await SqlServerTestDatabase.CreateAsync();
        var db = database.Context;
        var data = database.Data;
        var service = new AdminService(db);
        var queries = new ViwQueries(db);
        var definitions = await service.DefinitionsAsync(default);
        var definition = definitions.Where(x => x.Code == "official-best-goalkeeper").ShouldHaveSingleItem();
        definition.Name.ShouldBe("Melhor goleiro do campeonato");
        definition.Scope.ShouldBe("Championship");
        definition.RecipientKind.ShouldBe("Player");
        definitions.Count(x => x.Code == "official-ballon-dor").ShouldBe(1);
        (await db.AwardGrantRecords.CountAsync()).ShouldBe(0);

        db.Add(data.CreateIdentityLink());
        await db.SaveChangesAsync();
        var command = new AwardCommand
        {
            EditionId = data.Edition.Id,
            DefinitionId = definition.Id,
            SourcePlayerId = data.SourcePlayer.Id,
            Status = "Draft"
        };
        var draft = await service.SaveAwardAsync(null, command, "editor", default);
        (await queries.AwardsAsync(data.Edition.Slug, new PageRequest(), default))!.Items.ShouldBeEmpty();

        command.Status = "Confirmed";
        command.Version = draft.Version;
        var confirmed = await service.SaveAwardAsync(draft.Id, command, "editor", default);
        var award = (await queries.AwardsAsync(data.Edition.Slug, new PageRequest(), default))!.Items.ShouldHaveSingleItem();
        award.Id.ShouldBe(confirmed.Id);
        award.Code.ShouldBe(definition.Code);
        award.SourcePlayerId.ShouldBe(data.SourcePlayer.Id);
        award.Automatic.ShouldBeFalse();
        (await queries.PlayerAsync(data.Player.Slug, default))!.Awards!.ShouldHaveSingleItem().Award.Code.ShouldBe(definition.Code);

        command.Status = "Revoked";
        command.Version = confirmed.Version;
        await service.SaveAwardAsync(confirmed.Id, command, "editor", default);
        (await queries.AwardsAsync(data.Edition.Slug, new PageRequest(), default))!.Items.ShouldBeEmpty();
    }
}
