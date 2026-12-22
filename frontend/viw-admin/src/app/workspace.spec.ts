import { vi } from 'vitest';
import { DATE_PIPE_DEFAULT_OPTIONS, DatePipe } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of } from 'rxjs';
import { Api, Source } from './api';
import { ViwModal } from './modal';
import { Workspace } from './workspace';
import { ChampionshipSelection } from './championship-selection';

describe('Destinatários da premiação',()=>{
 afterEach(()=>TestBed.resetTestingModule());
 function setup(playerId?:string){
  const api={get:vi.fn(),all:vi.fn(),change:vi.fn(),session:()=>null};
  const route={data:of({section:'players'}),snapshot:{queryParamMap:convertToParamMap(playerId?{playerId}:{})}};
  TestBed.configureTestingModule({providers:[{provide:Api,useValue:api},{provide:ActivatedRoute,useValue:route}]});
  if(playerId)TestBed.overrideComponent(Workspace,{remove:{imports:[ViwModal]}});
  const workspace=TestBed.runInInjectionContext(()=>new Workspace());
  return {workspace,api};
 }
 const player={id:'p1',name:'Ana',slug:'ana',version:'atual',imageId:null};
 it('agrupa só a seleção no grid, sem perder nomes na busca nem registros no editor',()=>{
  const {workspace}=setup();
  workspace.definitions.set([{id:'sel',code:'selection-championship',name:'Seleção',scope:'Championship',recipientKind:'Player'}]);
  const award={id:'1',editionId:'e1',definitionId:'sel',sourcePlayerId:'s1',recipientName:'Ana',position:'Goleiro',
   status:'Confirmed',matchId:null,roundId:null,coachId:null,version:'v1'};
  const individual={...award,id:'2',definitionId:'craque',position:null};
  workspace.awards.set([award,individual,{...award,id:'3',sourcePlayerId:'s2',recipientName:'Bia'},
   {...award,id:'4',status:'Revoked',recipientName:'Cris',position:'Ala'},{...individual,id:'5'}]);
  const rows=workspace.awardRows();
  expect(rows).toHaveLength(3);
  expect(rows[0]).toMatchObject({recipients:'2 jogadores',position:'Goleiro',status:'Confirmado',search:'2 jogadores Ana Bia'});
  expect(workspace.awards()).toHaveLength(5);
 });
 it('mantém o rascunho e adiciona outro goleiro da mesma copa sem duplicar',async()=>{
  const {api}=setup();
  api.all.mockResolvedValue([source]);
  const fixture=TestBed.createComponent(ChampionshipSelection);
  fixture.componentRef.setInput('editionId','e1');
  fixture.componentRef.setInput('definitionId','seleção');
  fixture.componentRef.setInput('busy',false);
  fixture.componentRef.setInput('awards',[{id:'a1',editionId:'e1',definitionId:'seleção',sourcePlayerId:'s2',
   recipientName:'Bia',position:'Goleiro',status:'Draft',version:'v1',selectionPhotoId:'foto'}]);
  const editor=fixture.componentInstance;
  const save=vi.fn();editor.save.subscribe(save);
  fixture.detectChanges();await fixture.whenStable();
  expect(api.all).toHaveBeenCalledWith('admin/sources?editionId=e1');
  editor.search='Aurora';expect(editor.available()).toEqual([source]);
  editor.add(source);editor.add(source);editor.add({...source,id:'s3',editionId:'e2'});
  expect(editor.available()).toEqual([]);
  fixture.detectChanges();await fixture.whenStable();
  const selects:NodeListOf<HTMLSelectElement>=fixture.nativeElement.querySelectorAll('.member select');
  expect(Array.from(selects,s=>s.value)).toEqual(['Goleiro','Goleiro']);
  selects[1].value='Zagueiro';
  selects[1].dispatchEvent(new Event('change'));
  expect(source.position).toBe('Goleiro');
  editor.submit();
  expect(save).toHaveBeenCalledWith({status:'Draft',versions:{a1:'v1'},previousPhotoId:'foto',photo:null,removePhoto:false,
   members:[{sourcePlayerId:'s2',position:'Goleiro'},{sourcePlayerId:'s1',position:'Zagueiro'}]});
  editor.add({...source,id:'s4',position:null});
  editor.submit();
  expect(save.mock.lastCall?.[0].members[2]).toEqual({sourcePlayerId:'s4',position:'Jogador de linha'});
 });
 const source:Source={id:'s1',editionId:'e1',name:'Aninha',position:'Goleiro',teams:[{id:'t1',name:'Aurora'}],
  playerId:'p1',playerName:'Ana',linkId:'l1',version:'1'};
 it('abre pelo ID do relato e exibe o campeonato, a equipe e a posição da origem',async()=>{
  const {api}=setup('p1');
  api.all.mockImplementation(async path=>path==='v1/championships'?[{id:'e1',name:'Liga',year:2026,semester:1}]:[]);
  api.get.mockImplementation(async path=>path==='admin/identities/p1'?{player,sources:[source]}:[]);
  const fixture=TestBed.createComponent(Workspace);
  fixture.detectChanges();
  await vi.waitFor(()=>expect(fixture.componentInstance.person?.id).toBe('p1'));
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  const modal=fixture.nativeElement.querySelector('dialog');
  expect(modal.querySelector('[name=personName]').value).toBe('Ana');
  expect(modal.textContent).toContain('Liga · 2026/1');
  expect(modal.textContent).toContain('Aurora');
  expect(modal.textContent).toContain('Goleiro');
 });
 it('busca cadastros livres e troca uma união sem perder o motivo ou a versão atual',async()=>{
  const {workspace,api}=setup();
  const other={...source,id:'s2',playerId:null,linkId:null,playerName:null};
  api.get.mockResolvedValueOnce({player,sources:[source]}).mockResolvedValueOnce({items:[other],page:1,totalCount:1});
  await workspace.editPerson({...player,version:'desatualizada'});
  workspace.linkSearch='Ana & Cia';workspace.linkEdition='e1';
  await workspace.searchLinks();
  expect(api.get).toHaveBeenCalledWith('admin/sources?search=Ana+%26+Cia&page=1&unlinkedOnly=true&editionId=e1');
  workspace.addLink(other);
  expect(workspace.links()).toEqual([source]);
  workspace.removeLink(source);
  await workspace.savePerson();
  expect(api.change).not.toHaveBeenCalled();
  workspace.addLink({...other,playerId:'p2'});
  expect(workspace.links()).toEqual([]);
  workspace.addLink(other);
  workspace.personForm.reason='Homônimo';
  api.all.mockResolvedValue([]);
  await workspace.savePerson();
  expect(api.change).toHaveBeenCalledWith('PUT','admin/players/p1',{name:'Ana',slug:'ana',imageId:null,reason:'Homônimo',version:'atual',sourceIds:['s2']});
 });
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
