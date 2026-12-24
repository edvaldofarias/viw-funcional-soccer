import { Component, computed, effect, inject, signal, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { NgIcon } from '@ng-icons/core';
import {
 bootstrapPeople, bootstrapGrid, bootstrapIntersect, bootstrapTrophy, bootstrapPersonBadge,
 bootstrapShieldCheck, bootstrapClockHistory, bootstrapPersonLock, bootstrapBarChart,
 bootstrapKey, bootstrapList, bootstrapSun, bootstrapMoonStars, bootstrapSliders, bootstrapFlag, bootstrapHouse, bootstrapBell, bootstrapEye
} from '@ng-icons/bootstrap-icons';
import { Api, message, pendingRequests, sessionReady, Session } from './api';
import { ViwModal } from './modal';

function canReview(session: Session | null) {
  return session?.roles.some(role => role === 'Editor' || role === 'Administrator') ?? false;
}

export async function reviewerOnly() {
  const api = inject(Api);
  const router = inject(Router);
  await inject(sessionReady);
  return canReview(api.session()) || router.parseUrl('/players');
}

export async function administratorOnly() {
  const api = inject(Api);
  const router = inject(Router);
  await inject(sessionReady);
  return api.session()?.roles.includes('Administrator') || router.parseUrl('/players');
}

@Component({
 selector:'viw-admin', standalone:true, imports:[FormsModule,RouterLink,RouterLinkActive,RouterOutlet,NgIcon,ViwModal],
 templateUrl:'./app.html',
 host: {
   '[attr.data-bs-theme]':'theme()', '[attr.data-accent]':'accent()', '[class.rounded-actions]':'rounded()',
   '[class.app-wrapper]':'!!api.session() && !loading()'
 }
})
export class App implements OnInit {
 readonly pending = inject(pendingRequests);
 readonly navigating = inject(Router).currentNavigation;
 readonly icons = {bootstrapList,bootstrapSun,bootstrapMoonStars,bootstrapSliders,bootstrapBell};
 readonly links = [
   {group:'Gestão esportiva', path:'players', label:'Jogadores', icon:bootstrapPeople},
   {path:'positions', label:'Posições e goleiros', icon:bootstrapGrid},
   {path:'identities', label:'Unir jogadores', icon:bootstrapIntersect},
   {path:'awards', label:'Prêmios e seleções', icon:bootstrapTrophy},
   {path:'coaches', label:'Técnicos', icon:bootstrapPersonBadge},
   {path:'assignments', label:'Equipes e técnicos', icon:bootstrapShieldCheck},
   {group:'Administração', path:'audit', label:'Histórico de alterações', icon:bootstrapClockHistory},
   {reviewer:true, path:'wiki-reports', label:'Relatos da Wiki', icon:bootstrapBell},
   {admin:true, path:'home', label:'Home', icon:bootstrapHouse},
   {admin:true, path:'raio-x', label:'RAIO-X', icon:bootstrapEye},
   {admin:true, path:'championships', label:'Campeonatos', icon:bootstrapFlag},
   {admin:true, path:'accounts', label:'Contas e acessos', icon:bootstrapPersonLock},
   {admin:true, path:'visits', label:'Visitas', icon:bootstrapBarChart},
   {path:'password', label:'Minha senha', icon:bootstrapKey}
 ];
 readonly colors = ['Azul','Verde','Violeta'];
 readonly storageWarning = signal('');
 readonly theme = signal(this.preference('theme', ['light','dark'], globalThis.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'));
 readonly accent = signal(this.preference('accent', this.colors, 'Azul'));
 readonly rounded = signal(this.preference('shape', ['pill','standard'], 'standard') === 'pill');
 readonly menuOpen = signal(globalThis.matchMedia?.('(min-width: 961px)').matches ?? false);

 private preference(key:string, options:string[], fallback:string) {
   try {
     const value = localStorage.getItem('viw.admin.' + key);
     return value && options.includes(value) ? value : fallback;
   } catch {
     this.storageWarning.set('Não foi possível ler as preferências deste navegador.');
     return fallback;
   }
 }
 customize(theme:string, accent:string, rounded:boolean) {
   this.theme.set(theme);
   this.accent.set(accent);
   this.rounded.set(rounded);
   try {
     localStorage.setItem('viw.admin.theme', theme);
     localStorage.setItem('viw.admin.accent', accent);
     localStorage.setItem('viw.admin.shape', rounded ? 'pill' : 'standard');
     this.storageWarning.set('');
   } catch {
     this.storageWarning.set('Não foi possível salvar a aparência neste navegador.');
   }
 }
 closeMobileMenu() {
   if(globalThis.matchMedia?.('(max-width: 960px)').matches) this.menuOpen.set(false);
 }
 async record(outlet:RouterOutlet){
   const path=outlet.activatedRoute.snapshot.routeConfig?.path;
   if(!path)return;
   try{await this.api.change('POST','admin/visits',{path:'/'+path});}
   catch(e){this.error.set('Falha ao registrar visita. '+message(e));}
 }
 api=inject(Api);loading=signal(true);busy=signal(false);error=signal('');email='';password='';
 private readonly ready = inject(sessionReady);
 readonly reviewer = computed(() => canReview(this.api.session()));
 readonly unread = signal<number | null>(null);

 constructor() {
   effect(onCleanup => {
     const session = this.api.session();
     this.api.reportsChanged();
     if (!canReview(session)) {
       this.unread.set(null);
       return;
     }
     let active = true;
     const refresh = async () => {
       try {
         const count = await this.api.get<number>('admin/wiki-reports/unread', true);
         if (active) this.unread.set(count);
       } catch {
         if (active) this.unread.set(null);
       }
     };
     void refresh();
     const timer = setInterval(refresh, 60000);
     onCleanup(() => { active = false; clearInterval(timer); });
   });
 }
 async ngOnInit(){await this.ready;this.loading.set(false);}
 async login(){this.busy.set(true);this.error.set('');try{await this.api.login(this.email,this.password);this.password='';}catch(e){this.error.set(message(e));this.password='';}finally{this.busy.set(false);}}
 async logout(){this.busy.set(true);try{await this.api.logout();}catch(e){this.error.set(message(e));}finally{this.busy.set(false);}}
}
