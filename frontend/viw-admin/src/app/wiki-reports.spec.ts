import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { Api } from './api';
import { ViwModal } from './modal';
import { WikiReports } from './wiki-reports';

describe('Relatos da Wiki', () => {
  const report = {
    id: 'r1', playerId: 'p1', playerName: 'Ana', slug: 'ana', category: 'Outro',
    edition: null, missingTeams: null, incorrectTeams: null, relatedPlayer: null,
    details: 'Nome incorreto', evidence: null, createdAt: '2026-12-01T12:00:00Z',
    status: 'Enviado' as const, readAt: null, finishedAt: null, finishedBy: null, resolution: null
  };
  const read = {...report, status: 'Lido', readAt: '2026-12-02T12:00:00Z'};

  function setup() {
    const api = {get: vi.fn(), change: vi.fn(), reportsChanged: signal(0)};
    TestBed.configureTestingModule({providers: [{provide: Api, useValue: api}]});
    TestBed.overrideComponent(WikiReports, {remove: {imports: [ViwModal]}});
    return {api, page: TestBed.runInInjectionContext(() => new WikiReports())};
  }

  it('abre a Wiki na origem pública pelo ID, mesmo com o Admin em outro domínio', async () => {
    const {api} = setup();
    api.get.mockResolvedValue({items: [report], totalCount: 1, pageSize: 20, portalBaseUrl: 'https://portal.viw.test'});
    const fixture = TestBed.createComponent(WikiReports);
    fixture.detectChanges();
    await fixture.whenStable();
    api.change.mockResolvedValueOnce(read);
    await fixture.componentInstance.open(report);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('dialog a').href).toBe('https://portal.viw.test/wiki/jogadores/id/p1');
    expect(fixture.nativeElement.querySelector('dialog a[href="players?playerId=p1"]').target).toBe('_blank');
  });

  it('preserva o filtro e retorna à última página válida após uma leitura', async () => {
    const {api, page} = setup();
    page.status = 'Enviado';
    api.get.mockResolvedValueOnce({items: [], totalCount: 2, pageSize: 2})
      .mockResolvedValueOnce({items: [report], totalCount: 2, pageSize: 2});
    await page.load(2);
    expect(api.get.mock.calls).toEqual([['admin/wiki-reports?page=2&status=Enviado'], ['admin/wiki-reports?page=1&status=Enviado']]);
    expect(page.page).toBe(1);
    expect(page.result()?.items).toEqual([report]);
  });

  it.each(['Resolvido', 'Fechado'] as const)('exige justificativa e mantém o histórico em %s', async status => {
    const {api, page} = setup();
    const finished = {...read, status, finishedBy: 'Editor', resolution: 'Análise concluída', finishedAt: '2026-12-03T12:00:00Z'};
    api.change.mockResolvedValueOnce(read).mockResolvedValueOnce(finished);
    await page.open(report);
    expect(api.change).toHaveBeenCalledWith('POST', 'admin/wiki-reports/r1/read', {});
    expect(api.reportsChanged()).toBe(1);
    for (const value of ['  ', 'X'.repeat(3001)]) {
      page.resolution = value;
      await page.finish(status);
    }
    expect(api.change).toHaveBeenCalledOnce();
    page.resolution = ' Análise concluída ';
    await page.finish(status);
    expect(api.change).toHaveBeenLastCalledWith('POST', 'admin/wiki-reports/r1/finish', {status, resolution: finished.resolution});
    expect(page.selected()).toEqual(finished);
    await page.finish(status);
    expect(api.change).toHaveBeenCalledTimes(2);
  });

  it('preserva o texto e impede novo envio após conflito', async () => {
    const {api, page} = setup();
    api.change.mockResolvedValueOnce(read).mockRejectedValueOnce(new HttpErrorResponse({status:409}));
    await page.open(report);
    page.resolution = 'Corrigido';
    await page.finish('Resolvido');
    await page.finish('Fechado');
    expect(page.error()).toContain('Outra pessoa');
    expect(page.resolution).toBe('Corrigido');
    expect(api.change).toHaveBeenCalledTimes(2);
  });
});
