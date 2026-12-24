import { Component, OnInit, inject, signal } from '@angular/core';
import { Api, message } from './api';

interface Settings { enabled: boolean; version: string; }

@Component({
  selector: 'viw-raio-x',
  template: `
    <header class="page-header"><div><p class="eyebrow">VIW / Administração</p><h1>RAIO-X</h1></div></header>
    <section class="panel p-4">
      <p>Quando desativado, o RAIO-X sai dos menus do portal e os links diretos para a galeria e os perfis ficam indisponíveis. Os dados são preservados.</p>
      @if (settings(); as saved) {
        <div class="form-check form-switch mb-3">
          <input #toggle id="raio-x-enabled" type="checkbox" role="switch" class="form-check-input"
                 [checked]="enabled()" [disabled]="busy()" (change)="enabled.set(toggle.checked); notice.set('')" />
          <label class="form-check-label" for="raio-x-enabled">Exibir RAIO-X no portal</label>
        </div>
        <button type="button" [disabled]="busy() || saved.enabled === enabled()" (click)="save()">Salvar alteração</button>
      }
      @if (error()) {
        <p role="alert" class="error mt-3">{{error()}}</p>
        <button type="button" [disabled]="busy()" (click)="load()">Recarregar</button>
      }
      <p role="status" class="success mt-2 mb-0">{{notice()}}</p>
    </section>
  `
})
export class RaioX implements OnInit {
  private readonly api = inject(Api);
  readonly settings = signal<Settings | null>(null);
  readonly enabled = signal(false);
  readonly busy = signal(false);
  readonly notice = signal('');
  readonly error = signal('');

  ngOnInit() { return this.load(); }

  load() { return this.update(() => this.api.get<Settings>('admin/raio-x')); }

  async save() {
    const current = this.settings();
    if (!current || this.busy() || current.enabled === this.enabled()) return;
    await this.update(() => this.api.change<Settings>('PUT', 'admin/raio-x', {
      enabled: this.enabled(), version: current.version
    }));
    if (!this.error()) this.notice.set(this.enabled() ? 'RAIO-X ativado no portal.' : 'RAIO-X desativado no portal.');
  }

  private async update(request: () => Promise<Settings>) {
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    try {
      const saved = await request();
      this.settings.set(saved);
      this.enabled.set(saved.enabled);
    } catch (error) {
      this.error.set(message(error));
    } finally {
      this.busy.set(false);
    }
  }
}
