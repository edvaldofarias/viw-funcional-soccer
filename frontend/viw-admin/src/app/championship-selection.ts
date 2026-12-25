import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, apiUrl, Award, message, playerPositions, Source, sourceTeamNames } from './api';
import { jpeg } from './home-photo';
import { PlayerPhoto } from './player-photo';

@Component({
  selector: 'viw-championship-selection',
  imports: [FormsModule, PlayerPhoto],
  templateUrl: './championship-selection.html',
  styles: `img { display:block; max-width:100%; max-height:360px; margin:12px 0; border-radius:12px }
    .roster { max-height:300px; overflow:auto; margin:12px 0 }
    .member { display:flex; flex-wrap:wrap; align-items:center; gap:12px; margin-bottom:12px }
    .member strong { flex:1 1 180px }`
})
export class ChampionshipSelection implements OnInit {
  readonly apiUrl = apiUrl;
  private api = inject(Api);
  editionId = input.required<string>();
  definitionId = input.required<string>();
  awards = input.required<Award[]>();
  busy = input.required<boolean>();
  save = output<object>();
  players = signal<Source[]>([]);
  members: {sourcePlayerId:string; name:string; position:string}[] = [];
  original: Award[] = [];
  hasConfirmed = false;
  teamNames = sourceTeamNames;
  readonly outfield = 'Jogador de linha';
  readonly positions = [...playerPositions, this.outfield];
  search = '';
  status = 'Draft';
  photo = signal<string | null>(null);
  previousPhotoId: string | null = null;
  removePhoto = false;
  processing = signal(false);
  error = signal('');

  async ngOnInit() {
    this.original = this.awards().filter(a => a.editionId === this.editionId() &&
      a.definitionId === this.definitionId() && a.status !== 'Revoked');
    this.previousPhotoId = this.original[0]?.selectionPhotoId ?? null;
    this.hasConfirmed = this.original.some(a => a.status === 'Confirmed');
    if (this.original.length && this.original.every(a => a.status === 'Confirmed')) this.status = 'Confirmed';
    for (const a of this.original) {
      if (a.sourcePlayerId) this.members.push({sourcePlayerId:a.sourcePlayerId, name:a.recipientName ?? 'Jogador', position:a.position?.trim() ?? ''});
    }
    try {
      const players = await this.api.all<Source>('admin/sources?editionId=' + this.editionId());
      for (const member of this.members) {
        if (!member.position) member.position = players.find(p => p.id === member.sourcePlayerId)?.position?.trim() || this.outfield;
      }
      this.players.set(players);
    }
    catch (e) { this.error.set(message(e)); }
  }

  available() {
    const selected = new Set(this.members.map(m => m.sourcePlayerId));
    const term = this.search.trim().toLocaleLowerCase('pt-BR');
    return this.players().filter(p => !selected.has(p.id) &&
      `${p.name} ${sourceTeamNames(p)}`.toLocaleLowerCase('pt-BR').includes(term));
  }

  add(player: Source) {
    if (player.editionId !== this.editionId() || this.members.some(m => m.sourcePlayerId === player.id)) return;
    this.members.push({sourcePlayerId:player.id, name:player.name, position:player.position?.trim() || this.outfield});
    this.search = '';
  }

  async upload(file?: File) {
    if (!file || this.processing()) return;
    this.error.set('');
    this.processing.set(true);
    try {
      const image = await createImageBitmap(file);
      try {
        const scale = Math.min(1, 2048 / Math.max(image.width, image.height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.max(1, Math.round(image.width * scale));
        canvas.height = Math.max(1, Math.round(image.height * scale));
        canvas.getContext('2d')!.drawImage(image, 0, 0, canvas.width, canvas.height);
        const photo = jpeg(canvas);
        if (!photo) { this.error.set('Não foi possível gerar um JPEG de até 300 KB. Escolha outra imagem.'); return; }
        this.photo.set(photo);
        this.removePhoto = false;
      } finally { image.close(); }
    } catch { this.error.set('Não foi possível abrir a imagem. Escolha um arquivo JPEG, PNG ou WebP.'); }
    finally { this.processing.set(false); }
  }

  valid() {
    if (this.status === 'Revoked') return this.original.length > 0;
    return this.members.length > 0 && this.members.every(m => m.position.trim()) &&
      new Set(this.members.map(m => m.sourcePlayerId)).size === this.members.length;
  }

  submit() {
    if (this.busy() || this.processing() || !this.valid()) return;
    this.save.emit({
      status:this.status, versions:Object.fromEntries(this.original.map(a => [a.id, a.version])),
      members:this.status === 'Revoked' ? [] : this.members.map(m => ({sourcePlayerId:m.sourcePlayerId, position:m.position.trim()})),
      previousPhotoId:this.previousPhotoId, photo:this.photo(), removePhoto:this.removePhoto
    });
  }
}
