import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Pager } from './pager';

describe('Pager', () => {
  function render(page: number, totalPages: number) {
    const fixture: ComponentFixture<Pager> = TestBed.createComponent(Pager);
    fixture.componentRef.setInput('page', page);
    fixture.componentRef.setInput('totalPages', totalPages);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    const [previous, next] = Array.from(el.querySelectorAll('button'));
    const emitted: number[] = [];
    fixture.componentInstance.pageChange.subscribe((value) => emitted.push(value));
    return { el, previous, next, emitted };
  }

  it('shows the position and emits the neighbouring pages', () => {
    const { el, previous, next, emitted } = render(2, 5);

    expect(el.textContent).toContain('Page 2 of 5');
    previous.click();
    next.click();
    expect(emitted).toEqual([1, 3]);
  });

  it('disables Previous on the first page', () => {
    const { previous, next } = render(1, 5);

    expect(previous.disabled).toBe(true);
    expect(next.disabled).toBe(false);
  });

  it('disables Next on the last page', () => {
    const { previous, next } = render(5, 5);

    expect(previous.disabled).toBe(false);
    expect(next.disabled).toBe(true);
  });
});
