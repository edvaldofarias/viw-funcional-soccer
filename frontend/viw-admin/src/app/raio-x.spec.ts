import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { Api } from './api';
import { RaioX } from './raio-x';

it('salva o RAIO-X com a versão atual e não confirma uma alteração que falhou', async () => {
  const api = {
    get: vi.fn().mockResolvedValue({ enabled: true, version: 'a' }),
    change: vi.fn().mockResolvedValueOnce({ enabled: false, version: 'b' }).mockRejectedValueOnce(new Error())
  };
  TestBed.configureTestingModule({ providers: [{ provide: Api, useValue: api }] });
  const fixture = TestBed.createComponent(RaioX);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
  const toggle: HTMLInputElement = fixture.nativeElement.querySelector('input');
  expect(toggle.checked).toBe(true);
  toggle.click();
  await fixture.componentInstance.save();
  expect(api.change).toHaveBeenCalledWith('PUT', 'admin/raio-x', { enabled: false, version: 'a' });
  expect(fixture.componentInstance.notice()).toContain('desativado');
  toggle.click();
  await fixture.componentInstance.save();
  expect(api.change).toHaveBeenLastCalledWith('PUT', 'admin/raio-x', { enabled: true, version: 'b' });
  expect(fixture.componentInstance.error()).not.toBe('');
  expect(fixture.componentInstance.notice()).toBe('');
});
