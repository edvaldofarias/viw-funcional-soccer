import { Component, computed, inject, signal, OnInit, OnDestroy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DATE_PIPE_DEFAULT_OPTIONS, DatePipe, formatDate, JsonPipe } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { Subscription } from 'rxjs';
import { PlayerPhoto } from './player-photo';
import { ViwDataTable } from './data-table';
import { Api, message, Page, Person, Source, Definition, Edition, Award, Assignment, Audit, Account, Choice, sourceTeamNames } from './api';
import { ViwModal } from './modal';
import { ChampionshipSelection } from './championship-selection';

@Component({ selector: 'viw-workspace', standalone: true, imports: [FormsModule, DatePipe, JsonPipe, PlayerPhoto, ViwDataTable, ViwModal, ChampionshipSelection], providers: [{ provide: DATE_PIPE_DEFAULT_OPTIONS, useValue: { timezone: '-0300' } }], templateUrl: './workspace.html' })
export class Workspace implements OnInit, OnDestroy {
    readonly timestamp = Date.parse;
    readonly teamNames = sourceTeamNames;
    api = inject(Api); route = inject(ActivatedRoute); private subscription?: Subscription; private generation = 0; private targetGeneration = 0;
    section = signal('players'); busy = signal(false); error = signal(''); notice = signal(''); page = signal(1); total = signal(0);
    people = signal<Person[]>([]); sources = signal<Source[]>([]); awards = signal<Award[]>([]); assignments = signal<Assignment[]>([]); audit = signal<Audit[]>([]); accounts = signal<Account[]>([]);
    editions = signal<Edition[]>([]); definitions = signal<Definition[]>([]); teams = signal<Choice[]>([]); rounds = signal<Choice[]>([]); matches = signal<Choice[]>([]);
    search = ''; editionId = ''; targetSearch = ''; targets = signal<Person[]>([]); target: Person | null = null; source: Source | null = null; person: Person | null = null;
    personForm = { name: '', slug: '', reason: '' }; reason = ''; editingId: string | null = null; version = '';
    originalLinks: Source[] = [];
    links = signal<Source[]>([]);
    candidates = signal<Page<Source> | null>(null);
    linkSearch = '';
    linkEdition = '';
    awardForm = { definitionId: '', matchId: '', roundId: '', position: '', status: 'Draft' };
    assignmentForm = { teamId: '', coachId: '', roundId: '', startsAt: '', endsAt: '', reason: '' };
    accountForm = { email: '', password: '', role: 'Editor' }; passwordForm = { currentPassword: '', newPassword: '' }; securityEvents = signal<unknown[]>([]);
    titles: Record<string, string> = { players: 'Jogadores', identities: 'Unir jogadores', awards: 'Prêmios e seleções', coaches: 'Técnicos', assignments: 'Equipes e técnicos', audit: 'Histórico de alterações', accounts: 'Contas e acessos', password: 'Minha senha' };
    async ngOnInit() {
        this.subscription = this.route.data.subscribe(data => {
            this.generation++;
            this.section.set(data['section']);
            this.page.set(1);
            this.search = '';
            this.clear();
            void this.load(this.route.snapshot.queryParamMap.get('playerId'));
        });
        try { this.editions.set(await this.api.all<Edition>('v1/championships')); this.definitions.set(await this.api.get<Definition[]>('admin/award-definitions')); } catch (e) { this.error.set(message(e)); }
    }
    ngOnDestroy() { this.subscription?.unsubscribe(); this.generation++; }
    clear() { this.targetGeneration++; this.targetSearch = ''; this.person = null; this.source = null; this.target = null; this.targets.set([]); this.editingId = null; this.version = ''; this.reason = ''; this.error.set(''); this.notice.set(''); this.awardForm = { definitionId: '', matchId: '', roundId: '', position: '', status: 'Draft' }; this.assignmentForm = { teamId: '', coachId: '', roundId: '', startsAt: '', endsAt: '', reason: '' }; }
    async load(playerId: string | null = null) {
        const generation = ++this.generation; const section = this.section(); this.busy.set(true); this.error.set('');
        try {
            const q = '?search=' + encodeURIComponent(this.search);
            if (section === 'players' || section === 'coaches') { const rows = await this.api.all<Person>('admin/' + section + q); if (generation !== this.generation) return; this.people.set(rows); }
            if (section === 'players' && playerId) await this.openPlayer(playerId);
            if (section === 'identities') { const rows = await this.api.all<Source>('admin/sources' + q + (this.editionId ? '&editionId=' + this.editionId : '')); if (generation !== this.generation) return; this.sources.set(rows); }
            if (section === 'awards' || section === 'assignments') {
                if (!this.editionId) { this.awards.set([]); this.assignments.set([]); return; }
                const path = 'admin/' + section + '?editionId=' + this.editionId;
                if (section === 'awards') { const rows = await this.api.all<Award>(path); if (generation !== this.generation) return; this.awards.set(rows); }
                else { const rows = await this.api.all<Assignment>(path); if (generation !== this.generation) return; this.assignments.set(rows); }
            }
            if (section === 'audit') { const p = await this.api.get<Page<Audit>>('admin/audit?page=' + this.page()); if (generation !== this.generation) return; this.audit.set(p.items); this.total.set(p.totalCount); }
            if (section === 'accounts') { const rows = await this.api.all<Account>('admin/users'); if (generation !== this.generation) return; this.accounts.set(rows); const events = await this.api.get<Page<unknown>>('admin/users/events'); if (generation === this.generation) this.securityEvents.set(events.items); }
        } catch (e) { if (generation === this.generation) this.error.set(message(e)); } finally { if (generation === this.generation) this.busy.set(false); }
    }
    async filter() { this.page.set(1); this.clear(); await this.load(); }
    async paginate(delta: number) { this.page.update(x => x + delta); this.clear(); await this.load(); }
    async editionChanged() {
        this.clear(); this.page.set(1); const edition = this.editions().find(x => x.id === this.editionId); this.teams.set([]); this.rounds.set([]); this.matches.set([]); await this.load(); if (!edition) return; try {
            const detail = await this.api.get<{ rounds: Choice[] }>('v1/championships/' + edition.slug); this.rounds.set(detail.rounds);
            this.teams.set(await this.api.all<Choice>('v1/championships/' + edition.slug + '/teams'));
            const games = await this.api.all<{ id: string; home: { name: string } | null; away: { name: string } | null; scheduledAt: string | null }>('v1/championships/' + edition.slug + '/matches');
            this.matches.set(games.map(x => ({ id: x.id, name: (x.home?.name ?? 'A definir') + ' × ' + (x.away?.name ?? 'A definir') + (x.scheduledAt ? ' · ' + formatDate(x.scheduledAt, 'dd/MM/yyyy', 'en-US', '-0300') : '') + ' · ' + x.id.slice(0, 8) })));
        } catch (e) { this.error.set(message(e)); }
    }
    async run(action: () => Promise<unknown>, success: string) { if (this.busy()) return; this.busy.set(true); this.error.set(''); this.notice.set(''); try { await action(); this.clear(); await this.load(); this.notice.set(success); } catch (e) { this.error.set(message(e)); } finally { this.busy.set(false); } }
    editPerson(p: Person) {
        if (this.section() === 'players') return this.openPlayer(p.id);
        this.clear();
        this.person = p;
        this.personForm = { name: p.name, slug: p.slug, reason: '' };
    }
    async openPlayer(id: string) {
        this.clear();
        const generation = this.generation;
        this.busy.set(true);
        try {
            const { player, sources } = await this.api.get<{player: Person; sources: Source[]}>('admin/identities/' + encodeURIComponent(id));
            if (generation !== this.generation) return;
            this.person = player;
            this.personForm = { name: player.name, slug: player.slug, reason: '' };
            this.originalLinks = sources;
            this.links.set(sources);
            this.linkSearch = '';
            this.linkEdition = '';
            this.candidates.set(null);
        } catch (e) {
            if (generation === this.generation) this.error.set(message(e));
        } finally {
            if (generation === this.generation) this.busy.set(false);
        }
    }
    async searchLinks(page = 1) {
        if (this.busy() || !this.person || (!this.linkSearch.trim() && !this.linkEdition)) return;
        const generation = this.generation;
        this.busy.set(true);
        this.error.set('');
        this.candidates.set(null);
        const query = new URLSearchParams({ search: this.linkSearch.trim(), page: String(page), unlinkedOnly: 'true' });
        if (this.linkEdition) query.set('editionId', this.linkEdition);
        try {
            const result = await this.api.get<Page<Source>>('admin/sources?' + query);
            if (generation === this.generation) this.candidates.set(result);
        } catch (e) {
            if (generation === this.generation) this.error.set(message(e));
        } finally {
            if (generation === this.generation) this.busy.set(false);
        }
    }
    linkedEdition(source: Source) { return this.links().find(x => x.editionId === source.editionId); }
    addLink(source: Source) {
        if (this.linkedEdition(source) || (source.playerId && source.playerId !== this.person?.id)) return;
        this.links.update(rows => [...rows, source]);
    }
    removeLink(source: Source) { this.links.update(rows => rows.filter(x => x.id !== source.id)); }
    removedLinks() { return this.originalLinks.filter(s => !this.links().some(x => x.id === s.id)); }
    linksChanged() { return this.links().length !== this.originalLinks.length || this.removedLinks().length > 0; }
    dismissEditor(event: Event) {
        event.preventDefault();
        if (!this.busy()) this.clear();
    }
    savePerson() {
        const p = this.person;
        if (!p) return;
        const sourceIds = this.section() === 'players' && this.linksChanged() ? this.links().map(x => x.id) : undefined;
        if (sourceIds?.length === 0) { this.error.set('Mantenha pelo menos um cadastro vinculado.'); return; }
        const command = { ...this.personForm, imageId: p.imageId, version: p.version, sourceIds };
        return this.run(() => this.api.change('PUT', 'admin/' + this.section() + '/' + p.id, command), 'Cadastro atualizado e auditado.');
    }
    newCoach() { this.clear(); this.personForm = { name: '', slug: '', reason: '' }; this.editingId = 'new'; }
    createCoach() { return this.run(() => this.api.change('POST', 'admin/coaches', this.personForm), 'Técnico cadastrado.'); }
    async findTargets(coaches = false) {
        const request = ++this.targetGeneration; const edition = this.editionId; const scoped = this.section() === 'awards' && !coaches;
        const matchScoped = scoped && this.definition()?.scope === 'Match'; const matchId = this.awardForm.matchId;
        this.error.set(''); this.targets.set([]); this.target = null;
        if (scoped && !edition) return;
        if (matchScoped && !matchId) { this.error.set('Selecione a partida antes de buscar o destinatário.'); return; }
        try {
            if(scoped){const p=await this.api.get<Page<Source>>('admin/sources?editionId='+edition+'&search='+encodeURIComponent(this.targetSearch)+(matchScoped?'&matchId='+encodeURIComponent(matchId):''));
                if(request===this.targetGeneration && edition===this.editionId && (!matchScoped || matchId===this.awardForm.matchId))this.targets.set(p.items.map(x=>({id:x.id,name:x.name,slug:'',imageId:null,version:x.version})));return;}
            const p = await this.api.get<Page<Person>>('admin/' + (coaches ? 'coaches' : 'players') + '?search=' + encodeURIComponent(this.targetSearch) + (scoped ? '&editionId=' + encodeURIComponent(edition) : ''));
            if (request !== this.targetGeneration || edition !== this.editionId) return; this.targets.set(p.items);
        } catch (e) { if (request === this.targetGeneration) this.error.set(message(e)); }
    }
    chooseSource(s: Source) { this.clear(); this.source = s; this.targetSearch = ''; }
    link() { if (!this.source || !this.target) return; const s = this.source, t = this.target; return this.run(() => this.api.change('PUT', 'admin/sources/' + s.id + '/identity', { playerId: t.id, expectedLinkId: s.linkId, reason: this.reason }), 'Identidade atualizada. O vínculo anterior foi preservado no histórico.'); }
    definition() { return this.definitions().find(x => x.id === this.awardForm.definitionId); }
    changeMatch() { this.targetGeneration++; this.target = null; this.targets.set([]); }
    isSelection(id: string) { return this.definitions().some(d => d.id === id && d.code === 'selection-championship'); }
    readonly awardRows = computed(() => {
        const awards = this.awards();
        const selection = awards.filter(a => this.isSelection(a.definitionId));
        const active = selection.filter(a => a.status !== 'Revoked');
        const count = active.length;
        const recipients = count === 1 ? '1 jogador' : `${count} jogadores`;
        const status = !count ? 'Revogado' : active.every(a => a.status === 'Confirmed') ? 'Confirmado'
            : active.every(a => a.status === 'Draft') ? 'Rascunho' : 'Parcialmente confirmado';
        return awards.filter(a => a === selection[0] || !this.isSelection(a.definitionId)).map(award => {
            if (award === selection[0]) return {
                award, recipients, status,
                search: [recipients, ...active.map(a => a.recipientName)].join(' '),
                position: [...new Set(active.map(a => a.position).filter(Boolean))].join(', ') || '—'
            };
            const name = award.recipientName || 'Destinatário indisponível';
            return {
                award, recipients:name, search:name, position:award.position || '—',
                status:award.status === 'Confirmed' ? 'Confirmado' : award.status === 'Revoked' ? 'Revogado' : 'Rascunho'
            };
        });
    });
    saveSelection(command: object) {
        return this.run(() => this.api.change('PUT', `admin/championships/${this.editionId}/selection`, command),
            'Seleção salva. Apenas seleções confirmadas aparecem no portal.');
    }
    changeDefinition() {
        this.changeMatch(); this.awardForm.matchId = ''; this.awardForm.roundId = '';
        if (this.isSelection(this.awardForm.definitionId)) { this.editingId = null; this.version = ''; }
    }
    async editAward(a: Award) {
        if (this.isSelection(a.definitionId)) { this.clear(); this.awardForm.definitionId = a.definitionId; return; }
        this.clear(); this.editingId = a.id; this.version = a.version; this.awardForm = { definitionId: a.definitionId, matchId: a.matchId ?? '', roundId: a.roundId ?? '', position: a.position ?? '', status: a.status };
        if (a.sourcePlayerId) { this.target = {id:a.sourcePlayerId,name:a.recipientName??'Jogador',slug:'',imageId:null,version:''}; }
        else if (a.coachId) { this.targetSearch = ''; await this.findTargets(true); this.target = this.targets().find(x => x.id === a.coachId) ?? { id: a.coachId, name: a.recipientName ?? 'Técnico selecionado', slug: '', imageId: null, version: '' }; }
    }
    saveAward() { if (!this.target) return; const c = { ...this.awardForm, editionId: this.editionId, matchId: this.awardForm.matchId || null, roundId: this.awardForm.roundId || null, sourcePlayerId: this.definition()?.recipientKind === 'Player' ? this.target.id : null, coachId: this.definition()?.recipientKind === 'Coach' ? this.target.id : null, position: this.awardForm.position || null, version: this.version || null }; return this.run(() => this.api.change(this.editingId ? 'PUT' : 'POST', 'admin/awards' + (this.editingId ? '/' + this.editingId : ''), c), 'Premiação salva. Apenas prêmios confirmados aparecem no portal.'); }
    async editAssignment(a: Assignment) { this.clear(); this.editingId = a.id; this.version = a.version; this.assignmentForm = { teamId: a.teamId, coachId: a.coachId, roundId: a.roundId ?? '', startsAt: this.localDate(a.startsAt), endsAt: a.endsAt ? this.localDate(a.endsAt) : '', reason: '' }; this.target = { id: a.coachId, name: a.coachName ?? 'Técnico designado', slug: '', imageId: null, version: '' }; }
    localDate(value: string) { return formatDate(value, "yyyy-MM-dd'T'HH:mm", 'en-US', '-0300'); }
    saveAssignment() { const c = { ...this.assignmentForm, editionId: this.editionId, coachId: this.target?.id, roundId: this.assignmentForm.roundId || null, startsAt: new Date(this.assignmentForm.startsAt + '-03:00').toISOString(), endsAt: this.assignmentForm.endsAt ? new Date(this.assignmentForm.endsAt + '-03:00').toISOString() : null, version: this.version || null }; return this.run(() => this.api.change(this.editingId ? 'PUT' : 'POST', 'admin/assignments' + (this.editingId ? '/' + this.editingId : ''), c), 'Designação salva.'); }
    createAccount() { return this.run(async () => { await this.api.change('POST', 'admin/users', this.accountForm); this.accountForm = { email: '', password: '', role: 'Editor' }; }, 'Conta criada. Compartilhe a credencial por um canal seguro.'); }
    changeAccess(a: Account) { return this.run(() => this.api.change('PUT', 'admin/users/' + a.id + '/access', { enabled: !a.enabled }), 'Acesso atualizado; sessões anteriores invalidadas.'); }
    changePassword() { return this.run(async () => { await this.api.change('POST', 'admin/session/password', this.passwordForm); this.passwordForm = { currentPassword: '', newPassword: '' }; await this.api.csrf(); }, 'Senha alterada.'); }
    editionName(id: string) { const e = this.editions().find(x => x.id === id); return e ? e.name + ' · ' + e.year + '/' + e.semester : id; }
    categoryName(id: string) { return this.definitions().find(x => x.id === id)?.name ?? id; }
    teamName(id: string) { return this.teams().find(x => x.id === id)?.name ?? id; }
}
