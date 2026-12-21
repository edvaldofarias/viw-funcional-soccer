import { AfterViewInit, Directive, ElementRef, inject, OnDestroy } from '@angular/core';

@Directive({ selector: 'dialog[viwModal]' })
export class ViwModal implements AfterViewInit, OnDestroy {
    private readonly dialog = inject(ElementRef<HTMLDialogElement>).nativeElement;
    ngAfterViewInit() { this.dialog.showModal(); }
    ngOnDestroy() { this.dialog.close(); }
}
