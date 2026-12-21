import { vi } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { Api, Choice, Source, Edition } from './api';
import { Identities } from './identities';
import { Positions } from './positions';
describe('Identidades e posições por copa', () => {
    afterEach(() => TestBed.resetTestingModule());
    function setup() { const api = { all: vi.fn().mockResolvedValue([]), get: vi.fn().mockResolvedValue({ items: [], totalCount: 0 }), change: vi.fn().mockResolvedValue({}) }; TestBed.configureTestingModule({ providers: [{ provide: Api, useValue: api }] }); return { api, wizard: TestBed.runInInjectionContext(() => new Identities()) }; }
    const source = (id: string, cup: string): Source => ({ id, editionId: cup, name: id, playerId: null, playerName: null, linkId: null, position: null, version: 'version' });
    it('começa com cadastro escolhido e percorre somente outras copas', async () => {
        const { wizard } = setup(); wizard.editions.set([{ id: 'a' }, { id: 'b' }, { id: 'c' }] as Edition[]); await wizard.start(source('Felipinho', 'a'));
        expect(wizard.currentCup()).toBe('b'); expect(wizard.selected().length).toBe(1);
        wizard.choose(source('Meireles', 'b')); wizard.choose(source('Outro', 'b'));
        expect(wizard.selected().map(s => s.id)).toEqual(['Felipinho', 'Outro']);
    });
    it('cria pessoa com um cadastro sem pedir motivo', async () => {
        const { wizard, api } = setup(); wizard.selected.set([source('um', 'a')]); wizard.name = 'Nome final'; await wizard.save();
        expect(api.change).toHaveBeenCalledWith('POST', 'admin/identities', { name: 'Nome final', sourceIds: ['um'], version: null });
    });
    it('filtra cadastros sem Player por equipe e copa mesmo sem nome', async () => {
        const { wizard, api } = setup(); wizard.cup = 'copa'; wizard.team = 'equipe'; await wizard.load();
        expect(api.all).toHaveBeenCalledWith('admin/sources?search=&editionId=copa&teamId=equipe&unlinkedOnly=true');
    });
    it('abre somente com cadastros sem Player e inclui os vinculados ao desligar o filtro', async () => {
        const { api } = setup();
        const fixture = TestBed.createComponent(Identities);
        fixture.detectChanges();
        await fixture.whenStable();
        const toggle = fixture.nativeElement.querySelector('input[role="switch"]') as HTMLInputElement;
        expect(toggle.checked).toBe(true);
        expect(api.all).toHaveBeenLastCalledWith('admin/sources?search=&unlinkedOnly=true');
        fixture.componentInstance.search = 'Ana';
        toggle.click();
        expect(api.all).toHaveBeenLastCalledWith('admin/sources?search=Ana&unlinkedOnly=false');
    });
    it('filtra candidatos pelo time e limpa o time ao mudar de copa', async () => {
        const { wizard, api } = setup(); wizard.steps = [{ id: 'a' }, { id: 'b' }] as Edition[]; wizard.candidateTeam = 'equipe'; await wizard.candidates();
        expect(api.get).toHaveBeenLastCalledWith('admin/sources?editionId=a&search=&page=1&teamId=equipe');
        await wizard.move(1); expect(wizard.candidateTeam).toBe('');
        expect(api.get).toHaveBeenLastCalledWith('admin/sources?editionId=b&search=&page=1');
    });
    it('filtra goleiros pela copa e equipe', async () => {
        const { api } = setup(); const positions = TestBed.runInInjectionContext(() => new Positions()); positions.cup = 'copa'; positions.team = 'equipe'; positions.goalkeepers = true; await positions.load();
        expect(api.all).toHaveBeenCalledWith('admin/sources?editionId=copa&goalkeepers=true&search=&teamId=equipe');
    });
    it('identifica equipes sem goleiro antes da busca por nome e respeita a equipe selecionada', async () => {
        const { api } = setup(); const positions = TestBed.runInInjectionContext(() => new Positions());
        const covered = { id: 'a', name: 'Equipe A' }, missing = { id: 'b', name: 'Equipe B' };
        const transfer = { id: 'c', name: 'Equipe C' }, empty = { id: 'd', name: 'Equipe sem inscrições' };
        const keeper = { ...source('Carol', 'copa'), position: 'Goleiro', teams: [covered, transfer] };
        const rows = [
            { ...source('Ana A', 'copa'), teams: [covered] },
            { ...source('Ana B', 'copa'), teams: [missing] },
            { ...source('Ana C', 'copa'), teams: [covered, missing] },
            { ...source('Ana D', 'copa'), teams: [] }
        ];
        api.all.mockImplementation(async (path: string) => path === 'admin/sources?editionId=copa&goalkeepers=true' ? [keeper] : rows);
        positions.cup = 'copa'; positions.teams.set([covered, missing, transfer, empty]);
        positions.team = covered.id; positions.search = 'Ana'; positions.goalkeepers = true;

        await positions.withoutGoalkeeperChanged(true);
        expect(positions.goalkeepers).toBe(false);
        expect(positions.team).toBe('');
        expect(positions.visibleTeams()).toEqual([missing, empty]);
        expect(positions.rows().map(row => row.name)).toEqual(['Ana B', 'Ana C']);
        expect(api.all).toHaveBeenCalledWith('admin/sources?editionId=copa&goalkeepers=true');
        expect(api.all).toHaveBeenCalledWith('admin/sources?editionId=copa&goalkeepers=false&search=Ana');

        positions.team = missing.id;
        await positions.load();
        expect(api.all).toHaveBeenLastCalledWith('admin/sources?editionId=copa&goalkeepers=false&search=Ana&teamId=b');
        expect(positions.rows().map(row => row.name)).toEqual(['Ana B', 'Ana C']);

        positions.team = empty.id;
        await positions.load();
        expect(positions.team).toBe(empty.id);
        expect(positions.rows()).toEqual([]);

        positions.team = missing.id;
        positions.goalkeepers = true;
        await positions.goalkeepersChanged();
        expect(positions.withoutGoalkeeper()).toBe(false);
        expect(positions.visibleTeams()).toEqual([covered, missing, transfer, empty]);
        expect(api.all).toHaveBeenLastCalledWith('admin/sources?editionId=copa&goalkeepers=true&search=Ana&teamId=b');
    });
    it('atualiza o filtro após salvar um goleiro e limpa a equipe que deixou de atender', async () => {
        const { api } = setup(); const positions = TestBed.runInInjectionContext(() => new Positions());
        const team = { id: 'b', name: 'Equipe B' };
        const player = { ...source('Jogador', 'copa'), teams: [team] };
        let saved = false;
        api.all.mockImplementation(async (path: string) => path === 'admin/sources?editionId=copa&goalkeepers=true'
            ? saved ? [{ ...player, position: 'Goleiro' }] : []
            : [{ ...player, position: saved ? 'Goleiro' : null }]);
        api.change.mockImplementation(async () => { saved = true; return {}; });
        positions.cup = 'copa'; positions.team = team.id; positions.teams.set([team]);
        await positions.withoutGoalkeeperChanged(true);
        const selected = positions.rows()[0]; selected.position = 'Goleiro';

        await positions.save(selected);
        expect(api.change).toHaveBeenCalledWith('PUT', 'admin/sources/Jogador/position', { position: 'Goleiro', version: 'version' });
        expect(positions.team).toBe('');
        expect(positions.visibleTeams()).toEqual([]);
        expect(positions.rows()).toEqual([]);
        expect(positions.notice()).toContain('salva nesta copa');
    });
    it('descarta equipes de uma copa anterior que responder depois da copa atual', async () => {
        const { api } = setup(); const positions = TestBed.runInInjectionContext(() => new Positions());
        let resolveOld!: (teams: Choice[]) => void;
        const oldTeams = new Promise<Choice[]>(resolve => { resolveOld = resolve; });
        const team = { id: 'novo', name: 'Equipe nova' };
        const player = { ...source('Novo jogador', 'nova'), teams: [team] };
        api.all.mockImplementation(async (path: string) => {
            if (path === 'v1/championships/antiga/teams') return oldTeams;
            if (path === 'v1/championships/nova/teams') return [team];
            if (path === 'admin/sources?editionId=nova&goalkeepers=true') return [];
            if (path === 'admin/sources?editionId=nova&goalkeepers=false&search=') return [player];
            throw new Error('Consulta inesperada: ' + path);
        });
        positions.editions.set([
            { id: 'antiga', slug: 'antiga', name: 'Antiga', year: 2023, semester: 1 },
            { id: 'nova', slug: 'nova', name: 'Nova', year: 2024, semester: 1 }
        ]);
        positions.withoutGoalkeeper.set(true); positions.cup = 'antiga';
        const previous = positions.cupChanged();
        positions.cup = 'nova'; await positions.cupChanged();
        resolveOld([{ id: 'velho', name: 'Equipe antiga' }]); await previous;

        expect(positions.visibleTeams()).toEqual([team]);
        expect(positions.rows()).toEqual([player]);
        expect(api.all).not.toHaveBeenCalledWith('admin/sources?editionId=antiga&goalkeepers=true');
    });
    it('não interpreta falhas ou associações ausentes como equipes sem goleiro', async () => {
        const { api } = setup(); const positions = TestBed.runInInjectionContext(() => new Positions());
        positions.cup = 'copa'; positions.teams.set([{ id: 'a', name: 'Equipe A' }]);
        positions.rows.set([{ ...source('Anterior', 'copa'), teams: [] }]);
        api.all.mockRejectedValueOnce(new Error('Serviço indisponível'));
        await positions.withoutGoalkeeperChanged(true);
        expect(positions.error()).not.toBe('');
        expect(positions.rows()).toEqual([]);
        expect(positions.busy()).toBe(false);

        api.all.mockResolvedValueOnce([source('Goleiro sem equipes', 'copa')]);
        await positions.load();
        expect(positions.error()).not.toBe('');
        expect(positions.visibleTeams()).toEqual([]);

        api.all.mockResolvedValueOnce([]).mockResolvedValueOnce([source('Jogador sem equipes', 'copa')]);
        await positions.load();
        expect(positions.error()).not.toBe('');
        expect(positions.rows()).toEqual([]);
    });
    it('tenta carregar novamente as equipes quando a consulta da copa falha', async () => {
        const { api } = setup(); const positions = TestBed.runInInjectionContext(() => new Positions());
        const team = { id: 'a', name: 'Equipe A' };
        const player = { ...source('Jogador', 'copa'), teams: [team] };
        positions.editions.set([{ id: 'copa', slug: 'copa', name: 'Copa', year: 2024, semester: 1 }]);
        positions.cup = 'copa';
        api.all.mockRejectedValueOnce(new Error('Serviço indisponível'));
        await positions.cupChanged();
        expect(positions.error()).not.toBe('');

        api.all.mockResolvedValueOnce([team]).mockResolvedValueOnce([]).mockResolvedValueOnce([player]);
        await positions.withoutGoalkeeperChanged(true);
        expect(positions.error()).toBe('');
        expect(positions.visibleTeams()).toEqual([team]);
        expect(positions.rows()).toEqual([player]);
    });
    it('mostra o filtro e a equipe de cada jogador na tabela', async () => {
        const { api } = setup();
        const edition = { id: 'copa', slug: 'copa', name: 'Copa', year: 2024, semester: 1 };
        const covered = { id: 'a', name: 'Equipe A' }, missing = { id: 'b', name: 'Equipe B' };
        api.all.mockImplementation(async (path: string) => {
            if (path === 'v1/championships') return [edition];
            if (path === 'v1/championships/copa/teams') return [covered, missing];
            if (path === 'admin/sources?editionId=copa&goalkeepers=true') return [{ ...source('Goleiro', 'copa'), teams: [covered] }];
            if (path === 'admin/sources?editionId=copa&goalkeepers=false&search=') return [
                { ...source('Jogador A', 'copa'), teams: [covered] }, { ...source('Jogador B', 'copa'), teams: [missing] }
            ];
            throw new Error('Consulta inesperada: ' + path);
        });
        const fixture = TestBed.createComponent(Positions);
        fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();
        const cup = fixture.nativeElement.querySelector('.toolbar select') as HTMLSelectElement;
        cup.value = 'copa'; cup.dispatchEvent(new Event('change', { bubbles: true }));
        await vi.waitFor(() => expect(fixture.componentInstance.busy()).toBe(false));
        fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();

        const filter = Array.from(fixture.nativeElement.querySelectorAll('.filter-check') as NodeListOf<HTMLLabelElement>)
            .find(label => label.textContent?.includes('Somente equipes sem goleiro'))!;
        expect(filter.querySelector('input')!.disabled).toBe(false);
        filter.querySelector('input')!.click();
        await vi.waitFor(() => expect(fixture.componentInstance.busy()).toBe(false));
        fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();

        const team = fixture.nativeElement.querySelectorAll('.toolbar select')[1] as HTMLSelectElement;
        expect(Array.from(team.options, option => option.textContent?.trim())).toEqual(['Todas sem goleiro', 'Equipe B']);
        const body = fixture.nativeElement.querySelector('tbody') as HTMLElement;
        expect(body.textContent).toContain('Jogador B');
        expect(body.textContent).toContain('Equipe B');
        expect(body.textContent).not.toContain('Jogador A');
    });
    it('preserva a busca composta na API e não une candidatos automaticamente', async () => {
        const { wizard, api } = setup(); wizard.steps = [{ id: 'a' }] as Edition[]; wizard.candidateSearch = 'Edvaldo Farias';
        api.get.mockResolvedValue({ items: [source('E. Santana', 'a')], totalCount: 1 });
        await wizard.candidates();
        expect(api.get).toHaveBeenLastCalledWith('admin/sources?editionId=a&search=Edvaldo%20Farias&page=1');
        expect(wizard.selected()).toEqual([]);
    });
    it('mostra as equipes e um retrato maior em cada candidato', () => {
        const { api } = setup(); const fixture = TestBed.createComponent(Identities); const wizard = fixture.componentInstance;
        wizard.active.set(true); wizard.steps = [{ id: 'a' }] as Edition[];
        wizard.choices.set([{ ...source('Edvaldo', 'a'), teams: [{ id: 'home', name: 'Barcelona' }, { id: 'away', name: 'Aurora' }] }]);
        fixture.detectChanges();
        const card = fixture.nativeElement.querySelector('.choices button') as HTMLButtonElement;
        expect(card.textContent).toContain('Barcelona · Aurora');
        expect(card.querySelector('.admin-photo-large')).not.toBeNull();
        expect(wizard.teamNames(source('Sem elenco', 'a'))).toBe('Equipe não registrada');
        expect(api.change).not.toHaveBeenCalled();
    });
    it('explica a busca sem acentos e aproximada sem confirmar identidade automaticamente', () => {
        setup(); const fixture = TestBed.createComponent(Identities);
        fixture.componentInstance.active.set(true);
        fixture.componentInstance.steps = [{ id: 'a' }] as Edition[];
        fixture.detectChanges();
        const hint = fixture.nativeElement.querySelector('.hint') as HTMLElement;
        expect(hint.textContent).toContain('ignora acentos');
        expect(hint.textContent).toContain('pequenas diferenças de escrita');
        expect(hint.textContent).toContain('Nomes exatos aparecem primeiro');
        expect(hint.textContent).toContain('não confirmam a mesma pessoa');
    });
    it('mostra a foto e identificação da base acima da busca e dos candidatos', async () => {
        const { api } = setup();
        api.all.mockResolvedValue([{ id: 'a', name: 'EuroViw', year: 2024, semester: 2 }, { id: 'b', name: 'Copa VIW', year: 2025, semester: 1 }]);
        const fixture = TestBed.createComponent(Identities);
        fixture.detectChanges(); await fixture.whenStable();
        const wizard = fixture.componentInstance;
        const base = { ...source('base', 'a'), name: 'ALEF', teams: [{ id: 'uk', name: 'UCRÂNIA' }] };
        await wizard.start(base);
        wizard.choices.set([source('candidato', 'b')]);
        fixture.detectChanges();

        const reference = fixture.nativeElement.querySelector('.comparison-base') as HTMLElement;
        expect(reference.textContent).toContain('Jogador base de comparação');
        expect(reference.textContent).toContain('ALEF');
        expect(reference.textContent).toContain('EuroViw · 2024/2');
        expect(reference.textContent).toContain('UCRÂNIA');
        expect(reference.querySelector('.admin-photo-large')).not.toBeNull();
        expect(reference.querySelector('img')?.getAttribute('src')).toBe('/api/media/sourceplayers/base');
        for (const selector of ['form', '.choices']) {
            expect(reference.compareDocumentPosition(fixture.nativeElement.querySelector(selector)) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
        }
    });
    it('mantém a base original ao trocar copa, candidatos e seleção e limpa ao fechar o assistente', async () => {
        const { wizard } = setup();
        wizard.editions.set([{ id: 'a' }, { id: 'b' }, { id: 'c' }] as Edition[]);
        const base = source('base', 'a');
        await wizard.start(base);
        wizard.choose(source('outro', 'b'));
        await wizard.move(1);
        wizard.remove(base.id);
        wizard.choicePage = 2;
        await wizard.candidates(false);
        expect(wizard.basePlayer()).toBe(base);
        expect(wizard.selected().map(s => s.id)).toEqual(['outro']);

        wizard.cancel();
        expect(wizard.basePlayer()).toBeNull();
        const next = source('nova-base', 'b');
        await wizard.start(next);
        expect(wizard.basePlayer()).toBe(next);
    });
    it('usa na edição o cadastro clicado como base, não o primeiro vínculo retornado', async () => {
        const { wizard, api } = setup();
        wizard.editions.set([{ id: 'a' }, { id: 'b' }] as Edition[]);
        const clicked = { ...source('base', 'b'), playerId: 'pessoa' };
        const refreshed = { ...clicked, teams: [{ id: 'uk', name: 'UCRÂNIA' }] };
        api.get.mockResolvedValueOnce({ player: { name: 'ALEF', version: 'atual' }, sources: [source('primeiro', 'a'), refreshed] });

        await wizard.start(clicked);

        expect(wizard.basePlayer()).toBe(refreshed);
        expect(wizard.selected().length).toBe(2);
        expect(wizard.version).toBe('atual');
    });
});
