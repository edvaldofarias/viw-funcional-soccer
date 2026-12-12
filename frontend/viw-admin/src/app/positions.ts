import {Component,computed,inject,signal,OnInit,OnDestroy} from '@angular/core';
import {FormsModule} from '@angular/forms';
import {Api,Edition,Source,Choice,message} from './api';
import {PlayerPhoto} from './player-photo';
import {ViwDataTable} from './data-table';
@Component({selector:'viw-positions',standalone:true,imports:[FormsModule,PlayerPhoto,ViwDataTable],template:`
<header class="page-header"><div><p class="eyebrow">VIW / CADASTROS DAS COPAS</p><h1>Posições e goleiros</h1></div></header>
<p>Defina a posição nesta copa. Sem seleção, o jogador é de linha. Marque Goleiro para identificar quem defendeu a equipe; isso não altera outras copas.</p>
<p role="alert" class="error">{{error()}}</p><p role="status" class="success">{{notice()}}</p>
<div class="toolbar"><label>Copa<select [(ngModel)]="cup" (ngModelChange)="cupChanged()" [disabled]="busy()"><option value="">Selecione</option>@for(e of editions();track e.id){<option [value]="e.id">{{e.name}} · {{e.year}}/{{e.semester}}</option>}</select></label>
<label>Equipe<select [(ngModel)]="team" (ngModelChange)="load()" [disabled]="!cup||busy()"><option value="">{{withoutGoalkeeper()?'Todas sem goleiro':'Todas as equipes'}}</option>@for(t of visibleTeams();track t.id){<option [value]="t.id">{{t.name}}</option>}</select></label>
<label>Nome<input [(ngModel)]="search" (keyup.enter)="load()" maxlength="100" [disabled]="!cup||busy()"></label>
<label class="filter-check"><input type="checkbox" [(ngModel)]="goalkeepers" (ngModelChange)="goalkeepersChanged()" [disabled]="!cup||busy()"> Só goleiros</label>
<label class="filter-check"><input type="checkbox" [ngModel]="withoutGoalkeeper()" (ngModelChange)="withoutGoalkeeperChanged($event)" [disabled]="!cup||busy()"> Somente equipes sem goleiro</label>
<button (click)="load()" [disabled]="!cup||busy()">Buscar</button></div>
@if(!cup){<p>Selecione uma copa para listar os jogadores.</p>}
@if(withoutGoalkeeper()&&cup&&!busy()&&!error()&&!visibleTeams().length){<p role="status">Nenhuma equipe sem goleiro definido encontrada nesta copa.</p>}
@if(withoutGoalkeeper()&&cup&&!busy()&&!error()&&visibleTeams().length&&!rows().length){<p role="status">Nenhum jogador encontrado com os filtros atuais. Equipes sem inscrições continuam disponíveis no seletor.</p>}
<div class="panel table-responsive"><table class="table align-middle" [viwDataTable]="rows()"><thead><tr><th>Jogador</th><th>Equipe</th><th>Posição nesta copa</th><th data-dt-order="disable">Ações</th></tr></thead><tbody>@for(s of rows();track s.id){<tr><td [attr.data-order]="s.name" [attr.data-search]="s.name"><viw-player-photo [sourceId]="s.id" [name]="s.name"/> {{s.name}}</td><td>@for(t of s.teams??[];track t.id;let last=$last){<span>{{t.name}}{{last?'':' · '}}</span>}@empty{Equipe não registrada}</td><td [attr.data-order]="s.position||''" [attr.data-search]="s.position||'Jogador de linha'"><select [(ngModel)]="s.position" [disabled]="busy()"><option [ngValue]="null">Jogador de linha (não especificada)</option>@for(p of positions;track p){<option [value]="p">{{p}}</option>}</select></td><td><button [disabled]="busy()" (click)="save(s)">Salvar posição</button></td></tr>}</tbody></table></div>
`,styles:[`.toolbar{flex-wrap:wrap}.toolbar .filter-check{display:flex;align-items:center;gap:8px;flex:0 1 auto;min-height:44px}.filter-check input{width:auto;margin:0}`]})
export class Positions implements OnInit,OnDestroy{
 private generation=0;
 private teamLoadFailed=false;
 private missingTeamIds=signal<ReadonlySet<string>>(new Set());
 api=inject(Api);editions=signal<Edition[]>([]);teams=signal<Choice[]>([]);rows=signal<Source[]>([]);busy=signal(false);error=signal('');notice=signal('');cup='';team='';search='';goalkeepers=false;positions=['Goleiro','Zagueiro','Meio-campo','Ala','Atacante'];
 withoutGoalkeeper=signal(false);
 visibleTeams=computed(()=>this.withoutGoalkeeper()?this.teams().filter(team=>this.missingTeamIds().has(team.id)):this.teams());
 ngOnDestroy(){this.generation++;}
 async ngOnInit(){try{this.editions.set(await this.api.all<Edition>('v1/championships'));}catch(e){this.error.set(message(e));}}
 async cupChanged(){
  const generation=++this.generation;
  this.teamLoadFailed=false;this.team='';this.teams.set([]);this.missingTeamIds.set(new Set());this.rows.set([]);this.error.set('');
  if(!this.cup){this.busy.set(false);return;}
  const edition=this.editions().find(x=>x.id===this.cup);
  if(!edition){this.teamLoadFailed=true;this.error.set('Copa selecionada não encontrada.');this.busy.set(false);return;}
  this.busy.set(true);
  try{
   const teams=await this.api.all<Choice>('v1/championships/'+edition.slug+'/teams');
   if(generation!==this.generation)return;
   this.teams.set(teams);await this.load();
  }catch(e){if(generation===this.generation){this.teamLoadFailed=true;this.error.set(message(e));this.busy.set(false);}}
 }
 async goalkeepersChanged(){if(this.goalkeepers)this.withoutGoalkeeper.set(false);await this.load();}
 async withoutGoalkeeperChanged(value:boolean){this.withoutGoalkeeper.set(value);if(value)this.goalkeepers=false;await this.load();}
 async load(){
  if(this.teamLoadFailed){await this.cupChanged();return;}
  const generation=++this.generation;
  const cup=this.cup,search=this.search,goalkeepers=this.goalkeepers,without=this.withoutGoalkeeper();
  let team=this.team;
  if(!cup){this.rows.set([]);this.busy.set(false);return;}
  this.busy.set(true);this.error.set('');
  try{
   let missing:ReadonlySet<string>|undefined;
   if(without){
    const keepers=await this.api.all<Source>('admin/sources?editionId='+cup+'&goalkeepers=true');
    if(generation!==this.generation)return;
    const covered=new Set<string>();
    for(const keeper of keepers){
     if(!keeper.teams)throw new Error('Resposta da API sem equipes dos goleiros.');
     for(const registered of keeper.teams)covered.add(registered.id);
    }
    missing=new Set(this.teams().filter(candidate=>!covered.has(candidate.id)).map(candidate=>candidate.id));
    this.missingTeamIds.set(missing);
    if(team&&!missing.has(team)){team='';this.team='';}
   }
   const rows=await this.api.all<Source>('admin/sources?editionId='+cup+'&goalkeepers='+goalkeepers+'&search='+encodeURIComponent(search)+(team?'&teamId='+team:''));
   if(generation!==this.generation)return;
   if(missing){
    const available=missing;
    this.rows.set(rows.filter(source=>{
     if(!source.teams)throw new Error('Resposta da API sem equipes dos jogadores.');
     return source.teams.some(registered=>available.has(registered.id)&&(!team||registered.id===team));
    }));
   }else this.rows.set(rows);
  }catch(e){if(generation===this.generation){this.rows.set([]);this.missingTeamIds.set(new Set());this.error.set(message(e));}}
  finally{if(generation===this.generation)this.busy.set(false);}
 }
 async save(s:Source){this.busy.set(true);try{await this.api.change('PUT','admin/sources/'+s.id+'/position',{position:s.position,version:s.version});this.notice.set('Posição de '+s.name+' salva nesta copa.');await this.load();}catch(e){this.error.set(message(e));}finally{this.busy.set(false);}}
}
