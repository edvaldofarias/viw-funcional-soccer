import { Component, OnInit, inject, signal, viewChildren } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, Person, message } from './api';
import { HomeContent, HomeOrder, HomeText, Section, Teacher, sectionNames, validationError } from './home-content';
import { HomePhoto } from './home-photo';
import { ViwModal } from './modal';
import { HttpErrorResponse } from '@angular/common/http';

@Component({
  selector: 'viw-home',
  imports: [FormsModule, HomeText, HomeOrder, HomePhoto, ViwModal],
  templateUrl: './home.html',
  styles: `
    :host { display:block; max-width:1050px; margin:auto }
    .publish { position:sticky; top:var(--bar); z-index:2; box-shadow:0 6px 20px #0001 }
    .publish, details { padding:clamp(14px,2vw,24px); margin:12px 0 }
    summary { font-weight:700; font-size:1.05rem; cursor:pointer }
    summary span { float:right; font-size:.8rem; color:var(--muted) }
    summary .active { color:var(--accent) }
    details[open] summary { border-bottom:1px solid var(--line); padding-bottom:14px; margin-bottom:18px }
    article { border:1px solid var(--line); border-radius:12px; background:var(--paper); padding:16px; margin-bottom:16px }
    .switch { display:flex; align-items:center; gap:10px; cursor:pointer }
    .switch input { width:20px; height:20px }
    @media(max-height:550px) { .publish { position:static } }
  `
})
export class Home implements OnInit {
  private readonly api = inject(Api);
  private readonly photos = viewChildren(HomePhoto);
  readonly names = sectionNames;
  readonly states = 'AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO'.split(' ');
  readonly content = signal<HomeContent | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  coaches: Person[] = [];
  readonly creatingCoach = signal(false);
  readonly coachError = signal('');
  coachName = '';
  coachSlug = '';

  async ngOnInit() {
    if (!this.api.session()?.roles.includes('Administrator')) {
      this.error.set('Somente administradores podem editar a Home.');
      return;
    }
    try {
      const [content, coaches] = await Promise.all([
        this.api.get<HomeContent>('admin/home'), this.api.all<Person>('admin/coaches')
      ]);
      this.coaches = coaches;
      this.content.set(content);
    } catch (e) { this.error.set(message(e)); }
  }

  addCard(section: Section) {
    if (section.cards.length < 20) section.cards.push({
      enabled: true, label: '', title: '', highlight: '', description: '', action: '', url: ''
    });
  }

  addUnit() {
    const units = this.content()!.units;
    if (units.length < 50) units.push({
      name: '', city: '', state: '', street: '', postalCode: '', schedule: '', photoId: null, photo: null
    });
  }

  selectedCoaches() {
    return new Set(this.content()!.teachers.map(t => t.coachId));
  }

  addTeacher() {
    const teachers = this.content()!.teachers;
    if (teachers.length < 50) teachers.push({
      coachId: '', name: '', role: 'Professor da VIW', bio: '', photoId: null, photo: null
    });
  }

  selectCoach(teacher: Teacher, id: string) {
    teacher.coachId = id;
    teacher.name = this.coaches.find(c => c.id === id)?.name ?? '';
  }

  openCoach() {
    this.coachName = this.coachSlug = '';
    this.coachError.set('');
    this.creatingCoach.set(true);
  }

  suggestSlug(name: string) {
    this.coachName = name;
    this.coachSlug = name.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
      .replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '');
  }

  async createCoach() {
    const page = this.content();
    if (!page || this.busy() || page.teachers.length >= 50) return;
    this.busy.set(true);
    this.coachError.set('');
    try {
      const coach = await this.api.change<Person>('POST', 'admin/coaches', {
        name: this.coachName.trim(), slug: this.coachSlug, reason: 'Cadastro de professor pela Home'
      });
      this.coaches.push(coach);
      this.addTeacher();
      this.selectCoach(page.teachers[page.teachers.length - 1], coach.id);
      this.creatingCoach.set(false);
      this.error.set('');
      this.notice.set('Técnico cadastrado. Salve a Home para publicar o professor.');
    } catch (e) {
      this.coachError.set(e instanceof HttpErrorResponse && e.status === 409
        ? 'Este endereço já está em uso. Selecione o técnico existente ou altere o endereço.'
        : message(e));
    } finally { this.busy.set(false); }
  }

  async save() {
    const content = this.content();
    if (!content || this.busy()) return;
    this.notice.set('');
    if (this.photos().some(photo => photo.editing() || photo.loading())) {
      this.error.set('Aplique ou cancele o enquadramento das fotos antes de salvar.');
      return;
    }
    this.error.set(validationError(content));
    if (this.error()) return;
    this.busy.set(true);
    try {
      this.content.set(await this.api.change<HomeContent>('PUT', 'admin/home', content));
      this.notice.set('Home salva.');
    } catch (e) { this.error.set(message(e)); }
    finally { this.busy.set(false); }
  }
}
