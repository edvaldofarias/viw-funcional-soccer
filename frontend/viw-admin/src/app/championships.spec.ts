import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { Api } from './api';
import { Championships } from './championships';

describe('Encerramento de campeonatos', () => {
  afterEach(() => TestBed.resetTestingModule());

  function setup() {
    const preview = { status:'Active', championId:'time', championName:'Equipe', version:'v1', blockedReason:null, finished:1, pending:0 };
    const api = { get:vi.fn().mockResolvedValue(preview), change:vi.fn().mockResolvedValue({...preview, status:'Archived'}) };
    TestBed.configureTestingModule({ providers:[{ provide:Api, useValue:api }] });
    const screen = TestBed.runInInjectionContext(() => new Championships());
    screen.editionId = 'copa';
    return { screen, api };
  }

  it('exige confirmação e motivo e envia a equipe e a versão da prévia', async () => {
    const { screen, api } = setup();
    await screen.load();
    screen.reason = 'Final encerrada';
    await screen.close();
    expect(api.change).not.toHaveBeenCalled();
    screen.confirming.set(true);
    screen.reason = '     ';
    await screen.close();
    expect(api.change).not.toHaveBeenCalled();
    screen.reason = 'Final encerrada';
    await screen.close();
    expect(api.change).toHaveBeenCalledWith('POST', 'admin/championships/copa/closure',
      { championId:'time', version:'v1', reason:'Final encerrada' });
    expect(screen.preview()?.status).toBe('Archived');
    expect(screen.confirming()).toBe(false);
  });

  it('descarta a prévia depois de uma falha de confirmação', async () => {
    const { screen, api } = setup();
    await screen.load();
    api.change.mockRejectedValueOnce(new Error('Falha'));
    screen.confirming.set(true);
    screen.reason = 'Final encerrada';
    await screen.close();
    expect(screen.preview()).toBeNull();
    expect(screen.error()).toContain('Atualize a prévia');
  });
});
