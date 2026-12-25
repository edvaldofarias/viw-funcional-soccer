import { Component, ElementRef, Input, OnDestroy, ViewChild, signal } from '@angular/core';
import { apiUrl } from './api';
import { Photo } from './home-content';

export function drawCrop(canvas: HTMLCanvasElement, image: ImageBitmap, zoom: number, x: number, y: number) {
  const ctx = canvas.getContext('2d')!;
  const scale = Math.max(canvas.width / image.width, canvas.height / image.height) * zoom;
  const width = image.width * scale;
  const height = image.height * scale;
  ctx.fillStyle = '#fff';
  ctx.fillRect(0, 0, canvas.width, canvas.height);
  ctx.drawImage(image, (canvas.width - width) * x / 100, (canvas.height - height) * y / 100, width, height);
}

export function jpeg(canvas: HTMLCanvasElement) {
  for (let quality = 92; quality >= 12; quality -= 10) {
    const data = canvas.toDataURL('image/jpeg', quality / 100);
    if (!data.startsWith('data:image/jpeg;base64,')) break;
    const base64 = data.split(',')[1];
    if (base64 && atob(base64).length <= 300000) return base64;
  }
  return null;
}

@Component({
  selector: 'viw-home-photo',
  template: `
    <label>Foto · {{portrait ? '480 × 480' : '960 × 360'}} px
      <input type="file" #file accept="image/jpeg,image/png,image/webp" [disabled]="loading()"
             (change)="open(file.files?.[0]); file.value = ''">
    </label>
    <canvas #canvas width="0" height="0" [hidden]="!editing()" aria-label="Prévia do enquadramento"></canvas>
    @if (loading()) { <p role="status">Preparando foto…</p> }
    @if (editing()) {
      <div class="controls">
        <label>Zoom<input type="range" min="1" max="4" step=".05" [value]="zoom"
          (input)="zoom = $any($event.target).valueAsNumber; draw()"></label>
        <label>Posição X<input type="range" min="0" max="100" [value]="x"
          (input)="x = $any($event.target).valueAsNumber; draw()"></label>
        <label>Posição Y<input type="range" min="0" max="100" [value]="y"
          (input)="y = $any($event.target).valueAsNumber; draw()"></label>
      </div>
      <div class="actions">
        <button type="button" (click)="apply()">Aplicar foto</button>
        <button type="button" class="secondary" (click)="cancel()">Cancelar</button>
      </div>
    } @else if (target.photo || target.photoId) {
      <img [src]="target.photo ? 'data:image/jpeg;base64,' + target.photo : apiUrl('admin/home/photos/' + target.photoId)"
           alt="Foto selecionada" loading="lazy">
      <button type="button" class="secondary" [disabled]="loading()" (click)="remove()">Remover foto</button>
    }
    <p class="error mt-2" role="alert">{{error()}}</p>
  `,
  styles: `
    img, canvas { display:block; max-width:100%; max-height:320px; border-radius:12px; margin-bottom:12px }
    .controls { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr)); gap:12px }
  `
})
export class HomePhoto implements OnDestroy {
  readonly apiUrl = apiUrl;
  @Input({required: true}) target!: Photo;
  @Input() portrait = false;
  @ViewChild('canvas') canvas!: ElementRef<HTMLCanvasElement>;
  readonly loading = signal(false);
  readonly editing = signal<ImageBitmap | null>(null);
  readonly error = signal('');
  private destroyed = false;
  zoom = 1;
  x = 50;
  y = 50;

  async open(file?: File) {
    if (!file || this.loading()) return;
    this.cancel();
    this.loading.set(true);
    try {
      const image = await createImageBitmap(file);
      if (this.destroyed) { image.close(); return; }
      this.editing.set(image);
      this.zoom = 1;
      this.x = this.y = 50;
      this.canvas.nativeElement.width = this.portrait ? 480 : 960;
      this.canvas.nativeElement.height = this.portrait ? 480 : 360;
      this.draw();
    } catch {
      this.cancel();
      this.error.set('Não foi possível abrir a imagem. Escolha uma foto JPEG, PNG ou WebP.');
    } finally { this.loading.set(false); }
  }

  draw() {
    drawCrop(this.canvas.nativeElement, this.editing()!, this.zoom, this.x, this.y);
  }

  apply() {
    const photo = jpeg(this.canvas.nativeElement);
    if (!photo) {
      this.error.set('Não foi possível gerar um JPEG de até 300 KB. Escolha outra foto.');
      return;
    }
    this.target.photoId = null;
    this.target.photo = photo;
    this.cancel();
  }

  remove() {
    this.target.photoId = this.target.photo = null;
    this.error.set('');
  }

  cancel() {
    this.editing()?.close();
    this.editing.set(null);
    this.error.set('');
    this.canvas.nativeElement.width = 0;
  }

  ngOnDestroy() {
    this.destroyed = true;
    this.editing()?.close();
  }
}
