import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { HttpClient, HttpContext, HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { finalize, firstValueFrom } from 'rxjs';

export const pendingRequests = new InjectionToken('pendingRequests', { factory: () => signal(0) });
export const sessionReady = new InjectionToken('sessionReady', { factory: () => inject(Api).restore() });

const background = new HttpContextToken(() => false);
export const loadingInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.context.get(background)) return next(request);
  const pending = inject(pendingRequests);
  pending.update(count => count + 1);
  return next(request).pipe(finalize(() => pending.update(count => count - 1)));
};

export interface Page<T> { items: T[]; page: number; totalCount: number; }
export interface Person { id: string; name: string; slug: string; imageId: string | null; version: string; championships?: string[]; }
export interface Source { id: string; editionId: string; name: string; playerId: string | null; playerName: string | null; linkId: string | null; position: string | null; version: string; teams?: Choice[]; }
export const playerPositions: readonly string[] = ['Goleiro', 'Zagueiro', 'Meio-campo', 'Ala', 'Atacante'];
export function sourceTeamNames(source: Source) {
  return source.teams?.length ? source.teams.map(team => team.name).join(' · ') : 'Equipe não registrada';
}
export interface Definition { id: string; code: string; name: string; scope: string; recipientKind: string; }
export interface Edition { id: string; slug: string; name: string; year: number; semester: number; }
export interface Award { id: string; editionId: string; definitionId: string; matchId: string | null; roundId: string | null; sourcePlayerId: string | null; coachId: string | null; position: string | null; status: string; version: string; recipientName: string | null; selectionPhotoId?: string | null; }
export interface Assignment { id: string; editionId: string; teamId: string; coachId: string; roundId: string | null; startsAt: string; endsAt: string | null; version: string; coachName: string | null; }
export interface Session { id: string; email: string; roles: string[]; }
export interface Audit { id: string; entityType: string; entityId: string; actor: string; reason: string; beforeJson: string | null; afterJson: string | null; occurredAt: string; }
export interface Account { id: string; email: string; roles: string[]; enabled: boolean; }
export interface Choice { id: string; name: string; }
@Injectable({ providedIn: 'root' })
export class Api {
  private http = inject(HttpClient); private token = ''; session = signal<Session | null>(null);
  readonly reportsChanged = signal(0);
  async get<T>(path: string, silent = false) {
    const session = this.session();
    const context = new HttpContext().set(background, silent);
    try { return await firstValueFrom(this.http.get<T>(apiUrl(path), {context, withCredentials: true, timeout: silent ? 15000 : undefined})); }
    catch (error) {
      if (error instanceof HttpErrorResponse && error.status === 401 && session === this.session()) {
        this.session.set(null);
        this.token = '';
      }
      throw error;
    }
  }
  async csrf() { this.token = (await this.get<{ token: string }>('admin/session/csrf')).token; }
  async change<T>(method: string, path: string, body: unknown) {
    if (!this.token) await this.csrf();
    try { return await firstValueFrom(this.http.request<T>(method, apiUrl(path), { body, withCredentials: true, headers: { 'X-VIW-CSRF': this.token } })); }
    catch (error) { if (error instanceof HttpErrorResponse && error.status === 401) { this.session.set(null); this.token = ''; } throw error; }
  }
  async restore() { try { this.session.set(await this.get<Session>('admin/session')); await this.csrf(); } catch { this.session.set(null); } }
  async login(email: string, password: string) {
    await this.csrf();
    await this.change('POST', 'admin/session/login', { email, password });
    const session = await this.get<Session>('admin/session');
    await this.csrf();
    this.session.set(session);
  }
  async logout() { await this.change('POST', 'admin/session/logout', {}); this.session.set(null); this.token = ''; }
  async all<T>(path: string): Promise<T[]> {
    const values: T[] = []; for (let page = 1; page <= 1000; page++) { const result = await this.get<Page<T>>(path + (path.includes('?') ? '&' : '?') + 'page=' + page + '&pageSize=100'); values.push(...result.items); if (values.length >= result.totalCount) return values; if (!result.items.length) throw new Error('Consulta incompleta.'); } throw new Error('Consulta muito grande; refine a edição.');
  }
}
export function apiUrl(path: string): string {
  return (document.querySelector<HTMLMetaElement>('meta[name="viw-api"]')?.content ?? '') + '/api/' + path;
}

export function message(error: unknown): string {
  if (error instanceof HttpErrorResponse) { if (error.status === 401) return 'Sua sessão expirou. Entre novamente.'; if (error.status === 403) return 'Seu perfil não permite esta ação.'; if (error.status === 409) return 'O registro foi alterado ou conflita com outro cadastro. Recarregue antes de salvar.'; if (error.status === 429) return 'Muitas tentativas. Aguarde um minuto.'; if (error.status === 400) return error.error?.message ?? error.error?.title ?? 'Confira os campos. Se a sessão mudou, recarregue a página.'; return 'Serviço indisponível. Tente novamente em instantes.'; }
  return 'Não foi possível concluir. Tente novamente.';
}
