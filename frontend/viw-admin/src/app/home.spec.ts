import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { Api } from './api';
import { Home } from './home';
import { HomeContent, validLink, validationError } from './home-content';
import { HomePhoto, drawCrop, jpeg } from './home-photo';

describe('Publicação da Home', () => {
  const text = { enabled: true, label: '', title: '', highlight: '', description: '', action: '' };
  const teacher = { coachId: '1', name: 'Ana', role: 'Professora', bio: '', photoId: 'foto', photo: null };

  async function setup(role = 'Administrator', empty = false) {
    const page: HomeContent = {
      version: 'v1', enabled: true, legendsHome: false, instagram: 'viw', phone: '', message: '', units: [], teachers: empty ? [] : [{...teacher}],
      sections: [
        {...text, key: 'coaches', cards: []},
        {...text, key: 'training', cards: ['A','B'].map(title => ({...text, title, url: ''}))}
      ]
    };
    const api = {
      session: () => ({ roles: [role] }),
      all: vi.fn().mockResolvedValue(empty ? [] : [{ id: '1', name: 'Ana' }, { id: '2', name: 'Pedro' }]),
      get: vi.fn().mockResolvedValue(page),
      change: vi.fn().mockResolvedValue({...page, version: 'v2'})
    };
    TestBed.configureTestingModule({providers: [{ provide: Api, useValue: api }]});
    const fixture = TestBed.createComponent(Home);
    fixture.detectChanges();
    if (role === 'Administrator') await vi.waitFor(() => expect(fixture.componentInstance.content()).toBe(page));
    await fixture.whenStable();
    fixture.detectChanges();
    const root: HTMLElement = fixture.nativeElement;
    return { api, page, fixture, root, home: fixture.componentInstance };
  }

  afterEach(() => TestBed.resetTestingModule());

  it('publica Lendas sem substituir as seções institucionais', async () => {
    const { api, home, root, page } = await setup();
    const sections = structuredClone(page.sections);
    const select = root.querySelector<HTMLSelectElement>('select.form-select')!;
    select.selectedIndex = 1;
    select.dispatchEvent(new Event('change'));
    await home.save();
    expect(api.change).toHaveBeenCalledWith('PUT', 'admin/home', expect.objectContaining({legendsHome: true, sections}));
  });

  it('cadastra o primeiro técnico na Home e seleciona sem publicar os outros campos', async () => {
    const { api, home, page, root } = await setup('Administrator', true);
    page.message = 'Edição pendente';
    Array.from(root.querySelectorAll('button')).find(b => b.textContent.includes('Cadastrar novo professor'))!.click();
    expect(home.creatingCoach()).toBe(true);
    home.suggestSlug('João da Silva');
    api.change.mockResolvedValueOnce({id: '3', name: 'João da Silva'});
    await home.createCoach();
    expect(api.change).toHaveBeenCalledExactlyOnceWith('POST', 'admin/coaches',
      expect.objectContaining({name: 'João da Silva', slug: 'joao-da-silva'}));
    expect(page.teachers).toMatchObject([{coachId: '3', name: 'João da Silva'}]);
    expect(page.message).toBe('Edição pendente');
    expect(home.creatingCoach()).toBe(false);
  });

  it('não consulta nem salva conteúdo para Editor em acesso direto', async () => {
    const { api, home, root } = await setup('Editor');
    await home.save();
    expect(api.get).not.toHaveBeenCalled();
    expect(api.all).not.toHaveBeenCalled();
    expect(api.change).not.toHaveBeenCalled();
    expect(root.querySelector('button')).toBeNull();
  });

  it('envia cartões na nova ordem com a versão carregada e usa a resposta no próximo envio', async () => {
    const { api, home, root, page } = await setup();
    expect(api.get).toHaveBeenCalledWith('admin/home');
    expect(api.all).toHaveBeenCalledWith('admin/coaches');
    root.querySelector<HTMLButtonElement>('[aria-label="Subir Cartão 2"]')!.click();
    await home.save();
    expect(page.sections[1].cards.map(c => c.title)).toEqual(['B','A']);
    expect(api.change).toHaveBeenCalledWith('PUT', 'admin/home', page);
    await home.save();
    expect(api.change.mock.lastCall?.[2].version).toBe('v2');
  });

  it('desabilita o técnico já escolhido e impede duplicação no envio', async () => {
    const { api, home, page, root, fixture } = await setup();
    Array.from(root.querySelectorAll('button')).find(b => b.textContent.includes('Adicionar professor'))!.click();
    fixture.detectChanges();
    expect(root.querySelectorAll<HTMLSelectElement>('details select')[1].options[1].disabled).toBe(true);
    home.selectCoach(page.teachers[1], '1');
    await home.save();
    expect(api.change).not.toHaveBeenCalled();
    home.selectCoach(page.teachers[1], '2');
    await home.save();
    expect(api.change).toHaveBeenCalledOnce();
  });

  it('aceita o link legado sem mensagem e exige DDI para personalizar', async () => {
    const { page } = await setup();
    expect(validationError(page)).toBe('');
    page.message = 'Olá';
    for (const phone of ['', '012345678', '1234567', '+5512345678', '1234567890123456'])
      expect(validationError({...page, phone})).toContain('WhatsApp');
    page.phone = '5511999999999';
    expect(validationError(page)).toBe('');
  });

  it('restringe os destinos dos cartões Explore', () => {
    expect(validLink('/treinos')).toBe(true);
    expect(validLink('https://example.org')).toBe(true);
    for (const url of ['//example.org', '/\\example.org', 'http://example.org', 'https://', 'javascript:void(0)'])
      expect(validLink(url)).toBe(false);
  });

  it('preserva a foto até aplicar ou remover e bloqueia envio com recorte pendente', async () => {
    const { api, page, fixture, home, root } = await setup();
    const photo = fixture.debugElement.query(d => d.componentInstance instanceof HomePhoto).componentInstance as HomePhoto;
    expect(root.querySelector('img')?.getAttribute('src')).toBe('/api/admin/home/photos/foto');
    photo.editing.set({close: vi.fn()} as unknown as ImageBitmap);
    await home.save();
    expect(api.change).not.toHaveBeenCalled();
    photo.cancel();
    expect(page.teachers[0].photoId).toBe('foto');
    photo.remove();
    expect(page.teachers[0]).toMatchObject({photoId: null, photo: null});
  });

  it('preenche o quadro com zoom e deslocamento e reduz a qualidade até caber no limite em bytes', () => {
    const ctx = { drawImage: vi.fn(), fillRect: vi.fn() };
    const image = {width: 960, height: 720} as ImageBitmap;
    const toDataURL = vi.fn()
      .mockReturnValueOnce('data:image/jpeg;base64,' + btoa('a'.repeat(300001)))
      .mockReturnValueOnce('data:image/jpeg;base64,YQ==');
    const canvas = { width: 960, height: 360, getContext: () => ctx, toDataURL } as unknown as HTMLCanvasElement;
    drawCrop(canvas, image, 2, 25, 50);
    expect(ctx.drawImage).toHaveBeenCalledWith(image, -240, -540, 1920, 1440);
    expect(jpeg(canvas)).toBe('YQ==');
    expect(toDataURL.mock.calls[1][1]).toBeLessThan(toDataURL.mock.calls[0][1]);
  });
});
