import { bootstrapApplication } from '@angular/platform-browser';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { App, administratorOnly, reviewerOnly } from './app/app';
import { loadingInterceptor } from './app/api';
bootstrapApplication(App,{providers:[provideHttpClient(withInterceptors([loadingInterceptor])),provideRouter([
 {path:'',pathMatch:'full',redirectTo:'players'},
 {path:'wiki-reports',canActivate:[reviewerOnly],loadComponent:()=>import('./app/wiki-reports').then(m=>m.WikiReports)},
 {path:'home',canActivate:[administratorOnly],loadComponent:()=>import('./app/home').then(m=>m.Home)},
 {path:'raio-x',canActivate:[administratorOnly],loadComponent:()=>import('./app/raio-x').then(m=>m.RaioX)},
 {path:'visits',loadComponent:()=>import('./app/visits').then(m=>m.Visits)},
 {path:'championships',loadComponent:()=>import('./app/championships').then(m=>m.Championships)},
 {path:'identities',loadComponent:()=>import('./app/identities').then(m=>m.Identities)}, {path:'positions',loadComponent:()=>import('./app/positions').then(m=>m.Positions)},
 ...['players','awards','coaches','assignments','audit','accounts','password'].map(section=>({path:section,loadComponent:()=>import('./app/workspace').then(m=>m.Workspace),data:{section}})),
 {path:'**',redirectTo:'players'}
])]}).catch(()=>{document.body.textContent='Não foi possível abrir o Admin. Recarregue a página.';});
