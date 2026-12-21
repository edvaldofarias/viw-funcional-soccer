import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { Api, pendingRequests } from './api';
import { App, administratorOnly } from './app';

describe('Aparência e navegação do Admin', () => {
  const roles = signal<string[]>([]);

  beforeEach(() => {
    // O jsdom não implementa a abertura e o fechamento de diálogos nativos.
    HTMLDialogElement.prototype.showModal = function () { this.open = true; };
    HTMLDialogElement.prototype.close = function () { this.open = false; };
    roles.set([]);
    const storage = new Map<string, string>();
    vi.stubGlobal('localStorage', {
      getItem: (key: string) => storage.get(key) ?? null,
      setItem: (key: string, value: string) => storage.set(key, value)
    });
    const api = {
      restore: async () => {},
      session: () => ({ email: 'teste@example.test', roles: roles() })
    };
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: Api, useValue: api }] });
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal');
    Reflect.deleteProperty(HTMLDialogElement.prototype, 'close');
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('mantém a tela de carregamento até a última requisição terminar', async () => {
    const fixture = TestBed.createComponent(App);
    const pending = TestBed.inject(pendingRequests);
    fixture.detectChanges();
    await fixture.whenStable();
    const loader = () => fixture.nativeElement.querySelector('dialog.loading[open]');
    pending.set(2);
    fixture.detectChanges();
    expect(loader().textContent).toContain('Carregando');
    pending.set(1);
    fixture.detectChanges();
    expect(loader()).not.toBeNull();
    pending.set(0);
    fixture.detectChanges();
    expect(loader()).toBeNull();
  });

  it('restaura as escolhas de aparência ao reabrir o Admin', () => {
    const first = TestBed.createComponent(App);
    first.componentInstance.customize('dark', 'Violeta', true);
    first.destroy();
    const next = TestBed.createComponent(App);
    next.detectChanges();
    expect(next.nativeElement.dataset.bsTheme).toBe('dark');
    expect(next.nativeElement.dataset.accent).toBe('Violeta');
    expect(next.nativeElement.classList.contains('rounded-actions')).toBe(true);
  });

  it('mantém a escolha na tela e avisa se não puder gravá-la', () => {
    const fixture = TestBed.createComponent(App);
    vi.spyOn(localStorage, 'setItem').mockImplementation(() => { throw new DOMException(); });
    fixture.componentInstance.customize('light', 'Verde', false);
    fixture.detectChanges();
    expect(fixture.nativeElement.dataset.accent).toBe('Verde');
    expect(fixture.nativeElement.textContent).toContain('Não foi possível salvar');
  });

  it('aguarda a sessão e redireciona o acesso direto à Home sem perfil de administrador', async () => {
    const restore = vi.spyOn(TestBed.inject(Api), 'restore');
    roles.set(['Editor']);
    expect((await TestBed.runInInjectionContext(administratorOnly)).toString()).toBe('/players');
    roles.set(['Administrator']);
    expect(await TestBed.runInInjectionContext(administratorOnly)).toBe(true);
    expect(restore).toHaveBeenCalledOnce();
  });

  it('reserva contas, visitas, campeonatos e Home ao administrador', async () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const menu = () => fixture.nativeElement.querySelector('nav').textContent;
    expect(menu()).toContain('Jogadores');
    expect(menu()).not.toMatch(/Contas e acessos|Visitas|Campeonatos|Home/);
    roles.set(['Administrator']);
    fixture.detectChanges();
    expect(menu()).toContain('Visitas');
    expect(menu()).toContain('Home');
    expect(menu()).toContain('Campeonatos');
    expect(menu()).toContain('Contas e acessos');
  });
});
