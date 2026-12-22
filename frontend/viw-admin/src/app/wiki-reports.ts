import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, message } from './api';
import { ViwModal } from './modal';

type Outcome = 'Resolvido' | 'Fechado';
type Status = 'Enviado' | 'Lido' | Outcome;
interface Report {
  id: string; playerId: string; playerName: string; slug: string; category: string;
  edition: string | null; missingTeams: string | null; incorrectTeams: string | null;
  relatedPlayer: string | null; details: string; evidence: string | null;
  createdAt: string; status: Status; readAt: string | null; finishedAt: string | null;
  resolution: string | null; finishedBy: string | null;
}
interface ReportPage { items: Report[]; totalCount: number; pageSize: number; portalBaseUrl: string | null; }

@Component({
  selector: 'viw-wiki-reports',
  imports: [DatePipe, FormsModule, ViwModal],
  templateUrl: './wiki-reports.html',
  styles: `
    article, dialog { overflow-wrap:anywhere }
    dd { white-space:pre-wrap }
    h2 { font-size:1.25rem }
    h3 { font-size:1rem }
  `
})
export class WikiReports implements OnInit {
  private readonly api = inject(Api);
  readonly statuses: Status[] = ['Enviado', 'Lido', 'Resolvido', 'Fechado'];
  readonly result = signal<ReportPage | null>(null);
  readonly selected = signal<Report | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly conflict = signal(false);
  status: Status | '' = '';
  page = 1;
  resolution = '';

  ngOnInit() { void this.load(); }

  async load(page = 1) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.result.set(null);
    const filter = this.status ? '&status=' + this.status : '';
    const fetchPage = (n: number) => this.api.get<ReportPage>(`admin/wiki-reports?page=${n}${filter}`);
    try {
      const data = await fetchPage(page);
      // A leitura ou finalização pode remover o último item da página filtrada.
      this.page = Math.min(page, Math.max(1, Math.ceil(data.totalCount / data.pageSize)));
      this.result.set(this.page === page ? data : await fetchPage(this.page));
    } catch (error) {
      this.error.set(message(error));
    } finally {
      this.busy.set(false);
    }
  }

  async open(report: Report) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.conflict.set(false);
    this.resolution = '';
    try {
      const current = await this.api.change<Report>('POST', `admin/wiki-reports/${report.id}/read`, {});
      this.selected.set(current);
      this.api.reportsChanged.update(n => n + 1);
    } catch (error) {
      this.error.set(message(error));
    } finally {
      this.busy.set(false);
    }
  }

  async finish(status: Outcome) {
    const report = this.selected();
    const resolution = this.resolution.trim();
    if (this.busy() || this.conflict() || report?.status !== 'Lido' || !resolution || resolution.length > 3000) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const current = await this.api.change<Report>('POST', `admin/wiki-reports/${report.id}/finish`, {status, resolution});
      this.selected.set(current);
      this.api.reportsChanged.update(n => n + 1);
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.conflict.set(true);
        this.error.set('Outra pessoa alterou este relato. Volte à lista para atualizar os dados.');
      } else {
        this.error.set(message(error));
      }
    } finally {
      this.busy.set(false);
    }
  }

  close() {
    if (this.busy()) return;
    this.selected.set(null);
    void this.load(this.page);
  }
}
