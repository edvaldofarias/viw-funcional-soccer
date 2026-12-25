import { vi } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient, HttpErrorResponse, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { Api, Choice, Source, loadingInterceptor, message, pendingRequests } from './api';
import { Positions } from './positions';

describe('Sessão do Admin',()=>{
 it('envia credenciais e CSRF para a origem configurada',async()=>{
  const meta=document.createElement('meta');
  meta.name='viw-api';meta.content='https://api.example.org';document.head.prepend(meta);
  try {
   const {api,http}=setup();
   const pending=api.csrf();
   const request=http.expectOne('https://api.example.org/api/admin/session/csrf');
   expect(request.request.withCredentials).toBe(true);
   request.flush({token:'csrf'});await pending;
  } finally {meta.remove();}
 });
 afterEach(()=>{try{TestBed.inject(HttpTestingController).verify();}finally{TestBed.resetTestingModule();}});
 function setup(){TestBed.configureTestingModule({providers:[provideHttpClient(withInterceptors([loadingInterceptor])),provideHttpClientTesting()]});return {api:TestBed.inject(Api),http:TestBed.inject(HttpTestingController)};}
 it('mantém o carregamento até a última consulta terminar, inclusive com erro',async()=>{
  const {api,http}=setup();
  const pending=TestBed.inject(pendingRequests);
  const players=api.get('admin/players');
  const coaches=api.get('admin/coaches');
  http.expectOne('/api/admin/players').flush([]);
  await players;
  expect(pending()).toBe(1);
  http.expectOne('/api/admin/coaches').flush(null,{status:500,statusText:'Erro'});
  await expect(coaches).rejects.toBeInstanceOf(HttpErrorResponse);
  expect(pending()).toBe(0);
 });
 it('consulta a contagem sem bloquear a interface nem encerrar uma sessão posterior',async()=>{
  const {api,http}=setup();
  api.session.set({id:'1',email:'a@example.test',roles:['Editor']});
  const count=api.get('admin/wiki-reports/unread',true);
  expect(TestBed.inject(pendingRequests)()).toBe(0);
  api.session.set({id:'2',email:'b@example.test',roles:['Administrator']});
  http.expectOne('/api/admin/wiki-reports/unread').flush(null,{status:401,statusText:'Unauthorized'});
  await expect(count).rejects.toBeInstanceOf(HttpErrorResponse);
  expect(api.session()?.id).toBe('2');
 });
 it('coleta todas as páginas do grid mantendo os filtros antes da ordenação local',async()=>{
  const {api,http}=setup();
  const result=api.all<{id:number}>('admin/sources?editionId=copa&search=Nome');
  http.expectOne('/api/admin/sources?editionId=copa&search=Nome&page=1&pageSize=100')
   .flush({items:Array.from({length:100},(_,id)=>({id})),page:1,totalCount:101});
  await vi.waitFor(()=>{
   http.expectOne('/api/admin/sources?editionId=copa&search=Nome&page=2&pageSize=100')
    .flush({items:[{id:100}],page:2,totalCount:101});
  });
  expect((await result).map(row=>row.id)).toEqual(Array.from({length:101},(_,id)=>id));
 });
  it('considera goleiros de páginas posteriores ao localizar equipes sem goleiro',async()=>{
   const {http}=setup();const positions=TestBed.runInInjectionContext(()=>new Positions());
   const first={id:'a',name:'Equipe A'},second={id:'b',name:'Equipe B'},missing={id:'c',name:'Equipe C'};
   const source=(id:string,team:Choice):Source=>({id,editionId:'copa',name:id,playerId:null,playerName:null,linkId:null,position:'Goleiro',version:'v',teams:[team]});
   const player={...source('Jogador C',missing),position:null};
   positions.cup='copa';positions.teams.set([first,second,missing]);
   const result=positions.withoutGoalkeeperChanged(true);
   http.expectOne('/api/admin/sources?editionId=copa&goalkeepers=true&page=1&pageSize=100')
    .flush({items:Array.from({length:30},(_,id)=>source('Goleiro '+id,first)),page:1,totalCount:31});
   await vi.waitFor(()=>http.expectOne('/api/admin/sources?editionId=copa&goalkeepers=true&page=2&pageSize=100')
    .flush({items:[source('Goleiro B',second)],page:2,totalCount:31}));
   await vi.waitFor(()=>http.expectOne('/api/admin/sources?editionId=copa&goalkeepers=false&search=&page=1&pageSize=100')
    .flush({items:[player],page:1,totalCount:1}));
   await result;
   expect(positions.visibleTeams()).toEqual([missing]);expect(positions.rows()).toEqual([player]);
  });
 it('obtém token CSRF antes de enviar alteração, sem expor credencial em URL',async()=>{
  // Arrange
  const {api,http}=setup();
  // Act
  const result=api.change('PUT','admin/players/id',{name:'Léo'});
  http.expectOne('/api/admin/session/csrf').flush({token:'test-csrf'});
  // Assert
  await vi.waitFor(()=>{const mutation=http.expectOne('/api/admin/players/id');expect(mutation.request.headers.get('X-VIW-CSRF')).toBe('test-csrf');expect(mutation.request.body).toEqual({name:'Léo'});mutation.flush({});});
  await result;
 });
 it('encerra o estado local quando uma alteração retorna sessão expirada',async()=>{
  // Arrange
  const {api,http}=setup();api.session.set({id:'1',email:'teste@viw.test',roles:['Editor']});
  const csrf=api.csrf();http.expectOne('/api/admin/session/csrf').flush({token:'test'});await csrf;
  // Act
  const result=api.change('POST','admin/awards',{}).catch(e=>e);
  http.expectOne('/api/admin/awards').flush({}, {status:401,statusText:'Unauthorized'});await result;
  // Assert
  expect(api.session()).toBeNull();
 });
 it('distingue conflito de edição e falta de permissão',()=>{
  // Arrange
  setup();const conflict=new HttpErrorResponse({status:409});const forbidden=new HttpErrorResponse({status:403});
  // Act
  const conflictText=message(conflict);const forbiddenText=message(forbidden);
  // Assert
  expect(conflictText).toContain('Recarregue');expect(forbiddenText).toContain('perfil');
 });
});
