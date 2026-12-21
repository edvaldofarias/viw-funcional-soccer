import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Edition, message } from './api';
import { ViwModal } from './modal';

interface Closure {
  status: string;
  version: string;
  finished: number;
  pending: number;
  championId: string | null;
  championName: string | null;
  blockedReason: string | null;
}

@Component({
  selector: 'viw-championships',
  imports: [FormsModule, ViwModal],
  template: `
    <header class="page-header"><div><p class="eyebrow">VIW / Administração</p><h1>Campeonatos</h1></div></header>
    <p class="intro">O encerramento no Copa Fácil é importado automaticamente. Use o encerramento manual apenas se a competição já terminou e ainda aparece em andamento.</p>
    <div class="toolbar">
      <label>Campeonato
        <select class="form-select" [(ngModel)]="editionId" (ngModelChange)="load()" [disabled]="busy()">
          <option value="">Selecione uma edição</option>
          @for (edition of editions(); track edition.id) {
            <option [value]="edition.id">{{edition.name}} · {{edition.year}}/{{edition.semester}}</option>
          }
        </select>
      </label>
      <button class="secondary" [disabled]="!editionId || busy()" (click)="load()">Atualizar prévia</button>
    </div>
    <p class="error" role="alert">{{error()}}</p>
    <p class="success" role="status">{{notice()}}</p>
    @if (preview(); as result) {
      <section class="panel editor">
        <p class="eyebrow">{{result.status==='Archived' ? 'Encerrado' : result.status==='Active' ? 'Em andamento' : 'Em preparação'}}</p>
        <h2 class="mt-2">{{result.status==='Archived' ? 'Campeão' : 'Prévia do campeão'}}: {{result.championName || 'Indefinido'}}</h2>
        <p>Partidas encerradas: {{result.finished}} · Pendentes: {{result.pending}}</p>
        @if (result.blockedReason) {
          <p class="hint mb-0">{{result.blockedReason}}</p>
        } @else {
          <button aria-haspopup="dialog" [disabled]="busy()" (click)="confirming.set(true)">Forçar encerramento</button>
        }
      </section>
      @if (confirming()) {
        <dialog viwModal aria-labelledby="close-title" (cancel)="cancel()" (keydown.escape)="cancel()">
          <h2 id="close-title">Confirmar encerramento</h2>
          @for (edition of editions(); track edition.id) {
            @if (edition.id===editionId) {<p>{{edition.name}} · {{edition.year}}/{{edition.semester}}</p>}
          }
          <p class="review">Campeão: <strong>{{result.championName}}</strong></p>
          <p>Esta ação encerra a edição apenas na VIW. Correções do Copa Fácil continuarão atualizando o resultado.</p>
          <form (ngSubmit)="close()">
            <label>Motivo (mínimo de 5 caracteres)
              <textarea class="form-control" name="reason" required autofocus minlength="5" maxlength="200" [(ngModel)]="reason"></textarea>
            </label>
            <div class="actions">
              <button [disabled]="busy() || reason.trim().length < 5">Confirmar encerramento</button>
              <button class="secondary" type="button" [disabled]="busy()" (click)="cancel()">Cancelar</button>
            </div>
          </form>
        </dialog>
      }
    }
  `
})
export class Championships implements OnInit {
  readonly api = inject(Api);
  readonly editions = signal<Edition[]>([]);
  readonly preview = signal<Closure | null>(null);
  readonly error = signal('');
  readonly notice = signal('');
  readonly busy = signal(false);
  readonly confirming = signal(false);
  editionId = '';
  reason = '';

  async ngOnInit() {
    if (!this.api.session()?.roles.includes('Administrator')) {
      this.error.set('Somente administradores podem gerenciar campeonatos.');
      return;
    }
    try { this.editions.set(await this.api.all<Edition>('v1/championships')); }
    catch (e) { this.error.set(message(e)); }
  }

  private get path() { return 'admin/championships/' + this.editionId + '/closure'; }

  async load() {
    this.preview.set(null);
    this.notice.set('');
    this.error.set('');
    this.reason = '';
    if (!this.editionId) return;
    this.busy.set(true);
    try { this.preview.set(await this.api.get<Closure>(this.path)); }
    catch (e) { this.error.set(message(e)); }
    finally { this.busy.set(false); }
  }

  cancel() {
    if (!this.busy()) {
      this.confirming.set(false);
      this.reason = '';
    }
  }

  async close() {
    const result = this.preview();
    if (this.busy() || !this.confirming() || !result?.championId || result.blockedReason || this.reason.trim().length < 5) return;
    this.busy.set(true);
    try {
      this.preview.set(await this.api.change<Closure>('POST', this.path, {
        version: result.version, championId: result.championId, reason: this.reason.trim()
      }));
      this.notice.set('Campeonato encerrado na VIW. A sincronização com o Copa Fácil continua ativa.');
    } catch (e) {
      this.preview.set(null);
      this.error.set(message(e) + ' Atualize a prévia antes de tentar novamente.');
    } finally {
      this.busy.set(false);
      this.cancel();
    }
  }
}
