import { Component, Input } from '@angular/core';
import { FormsModule } from '@angular/forms';

interface TextFields {
  enabled: boolean;
  label: string;
  title: string;
  highlight: string;
  description: string;
  action: string;
}

export interface Card extends TextFields { url: string; }
export interface Section extends TextFields { key: string; cards: Card[]; }
export interface Photo { photoId: string | null; photo: string | null; }
export interface Unit extends Photo {
  name: string;
  city: string;
  state: string;
  street: string;
  postalCode: string;
  schedule: string;
}
export interface Teacher extends Photo { coachId: string; name: string; role: string; bio: string; }
export interface HomeContent {
  version: string;
  legendsHome: boolean;
  enabled: boolean;
  instagram: string;
  phone: string;
  message: string;
  sections: Section[];
  units: Unit[];
  teachers: Teacher[];
}

export const sectionNames: Record<string, string> = {
  hero: 'Abertura', fitness: 'Preparo físico', technique: 'Técnica', cup: 'Copa',
  gallery: 'Galeria', locations: 'Unidades', about: 'Sobre a VIW', training: 'Treinos',
  explore: 'Explore', coaches: 'Professores', social: 'Instagram', whatsapp: 'WhatsApp'
};

export function validLink(value: string) {
  if (/[\s\\]/.test(value)) return false;
  if (value.startsWith('/')) return !value.startsWith('//');
  return /^https:\/\/[^/]/i.test(value) && URL.canParse(value);
}

export function validationError(content: HomeContent) {
  if (content.phone && !/^[1-9]\d{7,14}$/.test(content.phone))
    return 'WhatsApp: informe 8 a 15 dígitos com DDI, sem zero inicial.';
  if (!content.phone && content.message) return 'WhatsApp: informe um número ou apague a mensagem.';
  if (!/^[a-zA-Z0-9_.]{1,30}$/.test(content.instagram))
    return 'Instagram: informe o perfil sem @, com até 30 letras, números, pontos ou sublinhados.';
  if (content.units.length > 50 || content.teachers.length > 50)
    return 'O limite é de 50 unidades e 50 professores.';
  for (const [i, unit] of content.units.entries()) {
    if (![unit.name, unit.city, unit.street, unit.postalCode, unit.schedule].every(v => v.trim()) ||
        !/^[A-Z]{2}$/.test(unit.state))
      return `Unidade ${i + 1}: preencha todos os campos e confira a UF.`;
  }
  const ids = content.teachers.map(t => t.coachId);
  if (ids.includes('') || new Set(ids).size !== ids.length)
    return 'Professores: escolha um técnico diferente para cada professor.';
  if (content.teachers.some(teacher => !teacher.role.trim()))
    return 'Professores: informe a função de cada técnico.';
  for (const section of content.sections) {
    if (section.cards.length > 20) return `${sectionNames[section.key]}: o limite é de 20 cartões.`;
    if (section.key === 'explore' && section.cards.some(card => !validLink(card.url)))
      return 'Explore: use um caminho local iniciado por / ou uma URL https:// válida.';
  }
  if (new TextEncoder().encode(JSON.stringify(content)).length > 16 * 1024 * 1024)
    return 'A publicação excede 16 MB. Aplique menos fotos por vez e salve em etapas.';
  return '';
}

@Component({
  selector: 'viw-home-text',
  imports: [FormsModule],
  template: `
    <div class="form-grid">
      @if (!titleOnly && section !== 'whatsapp') {
        <label>Chamada<input maxlength="200" [(ngModel)]="item.label"></label>
      }
      @if (section !== 'whatsapp') {
        <label>Título<input maxlength="200" [(ngModel)]="item.title"></label>
      }
      @if (!titleOnly && (card || ['hero','fitness','technique','cup','about','social'].includes(section))) {
        <label>Destaque<input maxlength="200" [(ngModel)]="item.highlight"></label>
        <label class="wide">Descrição<textarea class="form-control" maxlength="1000" [(ngModel)]="item.description"></textarea></label>
      }
      @if (card ? section === 'explore' : ['hero','cup','gallery','about','whatsapp'].includes(section)) {
        <label>Texto do botão<input maxlength="200" [(ngModel)]="item.action"></label>
      }
      @if (card && section === 'explore') {
        <label>Destino do botão<input required maxlength="1000" placeholder="/treinos ou https://…" [(ngModel)]="card.url"></label>
      }
    </div>
  `,
  styles: `.wide { grid-column:1/-1 }`
})
export class HomeText {
  @Input({required: true}) section!: string;
  @Input({required: true}) item!: Section | Card;
  get card() { return 'url' in this.item ? this.item : null; }
  get titleOnly() { return this.card && ['hero','about'].includes(this.section); }
}

@Component({
  selector: 'viw-home-order',
  template: `
    <div class="actions mb-3">
      <strong class="me-auto">{{label}} {{index + 1}}</strong>
      <button type="button" class="quiet" [disabled]="index === 0" (click)="move(-1)"
              [attr.aria-label]="'Subir ' + label + ' ' + (index + 1)">↑</button>
      <button type="button" class="quiet" [disabled]="index === list.length - 1" (click)="move(1)"
              [attr.aria-label]="'Descer ' + label + ' ' + (index + 1)">↓</button>
      <button type="button" class="secondary text-danger" (click)="list.splice(index, 1)">Remover</button>
    </div>
  `
})
export class HomeOrder {
  @Input({required: true}) label!: string;
  @Input({required: true}) index!: number;
  @Input({required: true}) list!: unknown[];

  move(offset: number) {
    this.list.splice(this.index + offset, 0, this.list.splice(this.index, 1)[0]);
  }
}
