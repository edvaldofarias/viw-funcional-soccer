import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { Api } from './api';
import { Visits } from './visits';

describe('Visitas', () => {
  it('abre links públicos e expande cada ranking sem alterar os demais', async () => {
    const rows = Array.from({length:6}, (_, i) => ({name:`copa-${i}`, views:6-i}));
    const get = vi.fn().mockResolvedValue({
      portalBaseUrl:'https://portal.viw.test', daily:[], recent:[], cups:rows, searches:[],
      pages:rows.map(row => ({...row, name:'/' + row.name})),
      players:rows.map((row, i) => ({...row, name:'Michel', slug:`atleta-${i}`}))
    });
    TestBed.configureTestingModule({providers:[provideRouter([]), {provide:Api, useValue:{get}}]});
    const fixture = TestBed.createComponent(Visits);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const root: HTMLElement = fixture.nativeElement;
    expect(root.textContent).toContain('Sem buscas registradas no período.');
    const cards = Array.from(root.querySelectorAll('.ranking')).slice(1);
    expect(cards.map(card => card.querySelector('a')?.href)).toEqual([
      'https://portal.viw.test/copa-0', 'https://portal.viw.test/campeonatos/copa-0',
      'https://portal.viw.test/wiki/jogadores/atleta-0'
    ]);
    for (const card of cards) {
      const button = card.querySelector('button')!;
      button.click();
      fixture.detectChanges();
      expect(card.querySelectorAll('a')).toHaveLength(6);
      expect(root.querySelectorAll('.ranking a')).toHaveLength(16);
      button.click();
      fixture.detectChanges();
      expect(card.querySelectorAll('a')).toHaveLength(5);
    }
  });

  it('mostra o relatório e remove os dados anteriores se o acesso for recusado', async () => {
    const at = '2026-12-18T18:30:00Z';
    const get = vi.fn().mockResolvedValueOnce({
      portalBaseUrl:'https://portal.viw.test',
      active: 1, views: 1, sessions: 1, successful: 0, failed: 0, cups: [], pages: [],
      searches: [{name:'léo', count:3}, {name:'<b>reis</b>', count:1}],
      players: [{slug:'jogador-1', name:'Michel', views:12}, {slug:'jogador-2', name:'Michel', views:4}],
      daily: [{day:'2026-12-18', views:1, sessions:1}],
      recent: [
        {id:1, at, first:at, last:at, session:'abc12345', event:'Portal', path:'/wiki', device:'Celular'},
        {id:2, at, first:at, last:at, session:'abc12345', event:'Portal', path:'/wiki/jogadores/jogador-1', device:'Celular', playerName:'Michel'},
        {id:3, at, first:at, last:at, session:'def12345', event:'Admin', path:'/admin/players', device:'Computador'}
      ]
    }).mockRejectedValueOnce(new HttpErrorResponse({status:403}));
    TestBed.configureTestingModule({providers:[provideRouter([]), {provide:Api, useValue:{get}}]});
    const fixture = TestBed.createComponent(Visits);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const root: HTMLElement = fixture.nativeElement;
    expect(get).toHaveBeenCalledWith('admin/visits?minutes=720');
    expect(root.querySelector<HTMLSelectElement>('select')?.value).toBe('minutes=720');
    const searches = root.querySelector('.breakdown .ranking');
    expect(searches?.querySelector('h2')?.textContent).toBe('Termos mais buscados');
    expect(Array.from(searches!.querySelectorAll('.line span'), row => row.textContent)).toEqual(['léo', '<b>reis</b>']);
    expect(Array.from(searches!.querySelectorAll('.count'), row => row.textContent)).toEqual(['3', '1']);
    expect(searches?.querySelector('a')).toBeNull();
    const players = root.querySelectorAll('.breakdown section:last-child .line');
    expect(Array.from(players, row => row.querySelector('a')?.textContent)).toEqual(['Michel', 'Michel']);
    expect(Array.from(players, row => row.querySelector('.count')?.textContent)).toEqual(['12', '4']);
    const links = Array.from(root.querySelectorAll<HTMLAnchorElement>('tbody a'));
    expect(links.map(link => [link.textContent, link.getAttribute('href')])).toEqual([
      ['/wiki', 'https://portal.viw.test/wiki'],
      ['Michel', 'https://portal.viw.test/wiki/jogadores/jogador-1'],
      ['/admin/players', '/players']
    ]);
    expect(root.querySelector('tbody')?.textContent).toContain('/wiki/jogadores/jogador-1');
    expect(root.querySelector('tbody')?.textContent).toContain('15:30:00');
    await fixture.componentInstance.load('days=30');
    fixture.detectChanges();
    expect(get).toHaveBeenLastCalledWith('admin/visits?days=30');
    expect(root.querySelector('table')).toBeNull();
    expect(root.querySelector('[role=alert]')?.textContent).toContain('perfil');
    fixture.destroy();
  });
});
