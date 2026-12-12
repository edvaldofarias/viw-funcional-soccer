import { vi } from 'vitest';
import { DATE_PIPE_DEFAULT_OPTIONS, DatePipe } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute } from '@angular/router';
import { Api } from './api';
import { Workspace } from './workspace';

describe('Destinatários da premiação',()=>{
 afterEach(()=>TestBed.resetTestingModule());
 function setup(){
  const api={get:vi.fn(),all:vi.fn(),change:vi.fn()};
  TestBed.configureTestingModule({providers:[{provide:Api,useValue:api},{provide:ActivatedRoute,useValue:{}}]});
  const workspace=TestBed.runInInjectionContext(()=>new Workspace());
  return {workspace,api};
 }
 it('exibe auditoria e designações no horário de Brasília sem offset',()=>{
  setup();
  const fixture=TestBed.createComponent(Workspace);
  const options=fixture.componentRef.injector.get(DATE_PIPE_DEFAULT_OPTIONS);
  const pipe=new DatePipe('en-US',undefined,options);
  expect(pipe.transform('2026-11-04T01:15:00Z','dd/MM/yyyy HH:mm:ss')).toBe('03/11/2026 22:15:00');
  fixture.destroy();
 });
 it('edita datas em Brasília e salva o mesmo instante em UTC',async()=>{
  const {workspace,api}=setup();
  expect(workspace.localDate('2026-11-04T01:15:00Z')).toBe('2026-11-03T22:15');
  workspace.section.set('assignments');workspace.editionId='copa';
  workspace.assignmentForm={teamId:'equipe',coachId:'tecnico',roundId:'',startsAt:'2026-11-03T22:15',endsAt:'2026-11-04T09:00',reason:'Correção'};
  workspace.target={id:'tecnico',name:'Técnico',slug:'',imageId:null,version:''};
  api.all.mockResolvedValue([]);
  await workspace.saveAssignment();
  expect(api.change).toHaveBeenCalledWith('POST','admin/assignments',expect.objectContaining({startsAt:'2026-11-04T01:15:00.000Z',endsAt:'2026-11-04T12:00:00.000Z'}));
  expect(workspace.error()).toBe('');
 });
 it('busca apenas jogadores da edição da premiação',async()=>{
  const {workspace,api}=setup();workspace.section.set('awards');workspace.editionId='copa-mundo';workspace.targetSearch='Pimenta';api.get.mockResolvedValue({items:[]});
  await workspace.findTargets();
  expect(api.get).toHaveBeenCalledWith('admin/sources?editionId=copa-mundo&search=Pimenta');
 });
 it('mantém busca global para unir identidades de campeonatos diferentes',async()=>{
  const {workspace,api}=setup();workspace.section.set('identities');workspace.editionId='copa-mundo';workspace.targetSearch='Edvaldo';api.get.mockResolvedValue({items:[]});
  await workspace.findTargets();
  expect(api.get).toHaveBeenCalledWith('admin/players?search=Edvaldo');
 });
 it('restringe a busca às equipes da partida selecionada',async()=>{
  const {workspace,api}=setup();workspace.section.set('awards');workspace.editionId='copa';
  workspace.definitions.set([{id:'craque',code:'match-star',name:'Craque',scope:'Match',recipientKind:'Player'}]);
  workspace.awardForm.definitionId='craque';workspace.awardForm.matchId='partida';workspace.targetSearch='Jorge';
  api.get.mockResolvedValue({items:[{id:'jogador',name:'Jorge',version:''}]});
  await workspace.findTargets();
  expect(api.get).toHaveBeenCalledWith('admin/sources?editionId=copa&search=Jorge&matchId=partida');
  expect(workspace.targets().map(x=>x.id)).toEqual(['jogador']);
 });
 it('exige partida antes da busca de craque',async()=>{
  const {workspace,api}=setup();workspace.section.set('awards');workspace.editionId='copa';
  workspace.definitions.set([{id:'craque',code:'match-star',name:'Craque',scope:'Match',recipientKind:'Player'}]);
  workspace.awardForm.definitionId='craque';await workspace.findTargets();
  expect(api.get).not.toHaveBeenCalled();expect(workspace.error()).toContain('Selecione a partida');
 });
 it.each(['partida','categoria'])('limpa destinatário e descarta busca pendente ao trocar %s',async(change)=>{
  const {workspace,api}=setup();workspace.section.set('awards');workspace.editionId='copa';
  workspace.definitions.set([{id:'craque',code:'match-star',name:'Craque',scope:'Match',recipientKind:'Player'}]);
  workspace.awardForm.definitionId='craque';workspace.awardForm.matchId='antiga';
  let resolve!:(value:unknown)=>void;api.get.mockReturnValue(new Promise(r=>resolve=r));
  const request=workspace.findTargets();
  workspace.target={id:'antigo',name:'Jorge',slug:'',imageId:null,version:''};
  if(change==='partida'){workspace.awardForm.matchId='nova';workspace.changeMatch();}else{workspace.changeDefinition();}
  resolve({items:[{id:'antigo',name:'Jorge',version:''}]});await request;
  expect(workspace.targets()).toEqual([]);expect(workspace.target).toBeNull();
 });
 it('descarta resultado antigo quando o campeonato muda',async()=>{
  const {workspace,api}=setup();workspace.section.set('awards');workspace.editionId='antiga';
  let resolve!:(value:unknown)=>void;api.get.mockReturnValue(new Promise(r=>resolve=r));
  const request=workspace.findTargets();workspace.editionId='nova';workspace.clear();resolve({items:[{id:'jogador-antigo'}]});await request;
  expect(workspace.targets()).toEqual([]);expect(workspace.target).toBeNull();
 });
 it('não busca destinatário sem campeonato selecionado',async()=>{
  const {workspace,api}=setup();workspace.section.set('awards');await workspace.findTargets();expect(api.get).not.toHaveBeenCalled();
 });
 it.each([
  ['players','admin/players?search=Nome'],
  ['coaches','admin/coaches?search=Nome'],
  ['identities','admin/sources?search=Nome&editionId=copa'],
  ['awards','admin/awards?editionId=copa'],
  ['assignments','admin/assignments?editionId=copa'],
  ['accounts','admin/users']
 ] as const)('carrega o conjunto completo da tabela %s mantendo os filtros',async(section,path)=>{
  const {workspace,api}=setup();workspace.section.set(section);workspace.search='Nome';workspace.editionId='copa';
  const rows=Array.from({length:45},(_,id)=>({id:String(id)}));
  api.all.mockResolvedValue(rows);api.get.mockResolvedValue({items:[]});
  await workspace.load();
  expect(api.all).toHaveBeenCalledWith(path);
  const grids={players:workspace.people,coaches:workspace.people,identities:workspace.sources,awards:workspace.awards,assignments:workspace.assignments,accounts:workspace.accounts};
  expect(grids[section]()).toEqual(rows);
  expect(workspace.error()).toBe('');
 });
 it('não substitui a tabela nova pelo resultado de uma consulta anterior',async()=>{
  const {workspace,api}=setup();let resolve!:(value:unknown)=>void;
  api.all.mockReturnValueOnce(new Promise(r=>resolve=r)).mockResolvedValueOnce([{id:'novo'}]);
  const previous=workspace.load();workspace.section.set('coaches');await workspace.load();
  resolve([{id:'antigo'}]);await previous;
  expect(workspace.people()).toEqual([{id:'novo'}]);
  expect(workspace.busy()).toBe(false);
 });
});
