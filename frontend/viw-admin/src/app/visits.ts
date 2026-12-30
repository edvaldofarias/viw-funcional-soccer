import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, message } from './api';
import { ViwDataTable } from './data-table';

interface Ranking { name: string; views: number; slug?: string }
interface Report {
  portalBaseUrl: string | null;
  active: number; views: number; sessions: number; successful: number; failed: number;
  daily: { day: string; views: number; sessions: number }[];
  cups: Ranking[]; players: Ranking[]; pages: Ranking[];
  searches: { name: string; count: number }[];
  recent: {
    id: number; at: string; first: string; last: string; event: string; path: string; session: string;
    device: string; location: string | null; account: string | null; playerName?: string | null;
  }[];
}

@Component({
  selector: 'viw-visits', imports: [DatePipe, RouterLink, ViwDataTable],
  template: `
    <header class="page-header"><div><p class="eyebrow">VIW / MONITORAMENTO</p><h1>Visitas</h1></div></header>
    <div class="toolbar">
      <label>Período<select #period [disabled]="busy()" (change)="load(period.value)">
        @for (option of periods; track option.value) {
          <option [value]="option.value" [selected]="option.value === defaultPeriod">{{option.label}}</option>
        }
      </select></label>
      <button [disabled]="busy()" (click)="load(period.value)">{{busy() ? 'Consultando…' : 'Atualizar'}}</button>
    </div>
    <p class="error" role="alert">{{error()}}</p>
    @if (report(); as data) {
      <div class="metrics">
        <div class="panel">Ativas em 5 min<strong>{{data.active}}</strong></div>
        <div class="panel">Sessões<strong>{{data.sessions}}</strong></div>
        <div class="panel">Páginas vistas<strong>{{data.views}}</strong></div>
        <div class="panel">Logins aceitos<strong>{{data.successful}}</strong></div>
        <div class="panel">Logins recusados<strong>{{data.failed}}</strong></div>
      </div>
      <p>Sessões por navegador, não pessoas. Portal e Admin são contados separadamente. Horário de Brasília.</p>
      <div class="breakdown">
        <section class="panel daily"><h2>Visitas por dia</h2>
          @for (day of data.daily; track day.day) {
            <div class="line"><b>{{day.day | date:'dd/MM'}}</b> {{day.views}} visualizações · {{day.sessions}} sessões</div>
          } @empty {<p>Sem visitas no período.</p>}
        </section>
        <section class="panel ranking"><h2>Termos mais buscados</h2>
          <div class="rows" [class.expanded]="expanded().searches">
            @for (item of expanded().searches ? data.searches : data.searches.slice(0, 5); track item.name) {
              <div class="line"><span>{{item.name}}</span><b class="count">{{item.count}}</b></div>
            } @empty {<p>Sem buscas registradas no período.</p>}
          </div>
          @if (data.searches.length > 5) {
            <button class="quiet" [attr.aria-expanded]="expanded().searches" aria-label="Alternar termos mais buscados"
              (click)="toggle('searches')">{{expanded().searches ? 'Ver menos' : 'Ver mais'}} ({{data.searches.length}})</button>
          }
        </section>
        @for (group of rankings; track group.key) {
          @let rows = data[group.key];
          @let open = expanded()[group.key];
          <section class="panel ranking"><h2>{{group.title}}</h2>
            <div class="rows" [class.expanded]="open">
              @for (item of open ? rows : rows.slice(0, 5); track item.slug ?? item.name) {
                <div class="line">
                  @if (data.portalBaseUrl) {
                    <a [href]="data.portalBaseUrl + group.prefix + (item.slug ?? item.name)" target="_blank" rel="noopener noreferrer">{{item.name}}</a>
                  } @else {<span>{{item.name}}</span>}
                  <b class="count">{{item.views}}</b>
                </div>
              } @empty {<p>Sem visualizações no período.</p>}
            </div>
            @if (rows.length > 5) {
              <button class="quiet" [attr.aria-expanded]="open" [attr.aria-label]="(open ? 'Ver menos: ' : 'Ver mais: ') + group.title"
                (click)="toggle(group.key)">{{open ? 'Ver menos' : 'Ver mais'}} ({{rows.length}})</button>
            }
          </section>
        }
      </div>
      <h2>Atividade recente</h2>
      <p>Até 500 eventos. A localização e o dispositivo são aproximados. A sessão agrupa os acessos do mesmo navegador.</p>
      <div class="panel table-responsive">
        <table class="table align-middle" [viwDataTable]="data.recent">
          <thead><tr><th>Data e hora</th><th>Evento</th><th>Conta</th><th>Sessão</th><th>Página</th><th>Dispositivo</th><th>Local</th></tr></thead>
          <tbody>@for (row of data.recent; track row.id) {
            <tr><td [attr.data-order]="row.at">{{row.at | date:'dd/MM/yyyy HH:mm:ss':'-0300'}}</td>
              <td>{{row.event}}</td><td>{{row.account || '—'}}</td>
              <td>{{row.session}}<small class="d-block">Entrada: {{row.first | date:'dd/MM HH:mm':'-0300'}}</small>
                <small class="d-block">Última: {{row.last | date:'dd/MM HH:mm':'-0300'}}</small></td>
              <td>
                @if (row.event === 'Portal' && data.portalBaseUrl) {
                  <a [href]="data.portalBaseUrl + row.path" target="_blank" rel="noopener noreferrer">{{row.playerName ?? row.path}}</a>
                } @else if (row.event === 'Admin' && row.path.startsWith('/admin/')) {
                  <a [routerLink]="row.path.slice(6)">{{row.path}}</a>
                } @else {<span>{{row.playerName ?? row.path}}</span>}
                @if (row.playerName) {<small class="d-block">{{row.path}}</small>}
              </td><td>{{row.device}}</td><td>{{row.location || 'Não informado'}}</td></tr>
          }</tbody>
        </table>
      </div>
    }
  `,
  styles: [`
    .metrics,.breakdown{display:grid;gap:14px;margin-block:20px;grid-template-columns:repeat(auto-fit,minmax(min(100%,150px),1fr))}
    .metrics strong{display:block;font-size:2rem}
    .breakdown{grid-template-columns:repeat(auto-fit,minmax(min(100%,270px),1fr))}
    .daily{max-height:285px;overflow:auto}
    .ranking{display:flex;flex-direction:column;min-width:0}
    .rows.expanded{max-height:50vh;overflow:auto}
    .ranking button{align-self:start;margin-top:10px}
    .line a,td a{color:var(--accent);text-decoration:underline}
    .line{display:flex;justify-content:space-between;gap:12px;padding-block:8px;overflow-wrap:anywhere}
    .count{flex:none;white-space:nowrap;font-variant-numeric:tabular-nums;text-align:right}
    h2{font-size:1.1rem}td{overflow-wrap:anywhere;min-width:98px}
  `]
})
export class Visits implements OnInit {
  private api = inject(Api);
  readonly rankings = [
    {key:'pages', title:'Páginas do portal', prefix:''},
    {key:'cups', title:'Copas mais vistas', prefix:'/campeonatos/'},
    {key:'players', title:'Jogadores na Wiki', prefix:'/wiki/jogadores/'}
  ] as const;
  readonly periods = [
    {value:'minutes=30', label:'Últimos 30 minutos'}, {value:'minutes=60', label:'Última 1 hora'},
    {value:'minutes=180', label:'Últimas 3 horas'}, {value:'minutes=360', label:'Últimas 6 horas'},
    {value:'minutes=720', label:'Últimas 12 horas'}, {value:'minutes=1440', label:'Último 1 dia (24 horas)'},
    {value:'days=1', label:'Hoje'}, {value:'days=7', label:'Últimos 7 dias'}, {value:'days=30', label:'Últimos 30 dias'}
  ] as const;
  readonly defaultPeriod = 'minutes=720';
  expanded = signal({pages:false, cups:false, players:false, searches:false});
  report = signal<Report | null>(null);
  busy = signal(false);
  error = signal('');

  ngOnInit() { void this.load(this.defaultPeriod); }

  toggle(key: 'pages' | 'cups' | 'players' | 'searches') {
    this.expanded.update(state => ({...state, [key]: !state[key]}));
  }

  async load(period: string) {
    this.busy.set(true);
    this.error.set('');
    try {
      this.report.set(await this.api.get<Report>('admin/visits?' + period));
      this.expanded.set({pages:false, cups:false, players:false, searches:false});
    }
    catch (e) { this.report.set(null); this.error.set(message(e)); }
    finally { this.busy.set(false); }
  }
}
