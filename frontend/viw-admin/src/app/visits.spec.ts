import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { vi } from 'vitest';
import { Api } from './api';
import { Visits } from './visits';

describe('Visitas', () => {
  it('mostra o relatório e remove os dados anteriores se o acesso for recusado', async () => {
    const at = '2026-12-18T18:30:00Z';
    const get = vi.fn().mockResolvedValueOnce({
      active: 1, views: 1, sessions: 1, successful: 0, failed: 0, cups: [], pages: [],
      players: [{slug:'jogador-1', name:'Michel', views:12}, {slug:'jogador-2', name:'Michel', views:4}],
      daily: [{day:'2026-12-18', views:1, sessions:1}],
      recent: [{id:1, at, first:at, last:at, session:'abc12345', event:'Portal', path:'/wiki', device:'Celular'}]
    }).mockRejectedValueOnce(new HttpErrorResponse({status:403}));
    TestBed.configureTestingModule({providers:[{provide:Api, useValue:{get}}]});
    const fixture = TestBed.createComponent(Visits);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const root: HTMLElement = fixture.nativeElement;
    const players = root.querySelectorAll('.breakdown section:last-child .line');
    expect(Array.from(players, row => row.querySelector('span')?.textContent)).toEqual(['Michel', 'Michel']);
    expect(Array.from(players, row => row.querySelector('.count')?.textContent)).toEqual(['12', '4']);
    expect(root.querySelector('tbody')?.textContent).toContain('/wiki');
    expect(root.querySelector('tbody')?.textContent).toContain('15:30:00');
    await fixture.componentInstance.load('30');
    fixture.detectChanges();
    expect(get).toHaveBeenLastCalledWith('admin/visits?days=30');
    expect(root.querySelector('table')).toBeNull();
    expect(root.querySelector('[role=alert]')?.textContent).toContain('perfil');
    fixture.destroy();
  });
});
