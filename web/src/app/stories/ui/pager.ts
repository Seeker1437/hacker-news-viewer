import { Component, input, output } from '@angular/core';

@Component({
  selector: 'app-pager',
  template: `
    <nav aria-label="Pagination">
      <button type="button" [disabled]="page() <= 1" (click)="pageChange.emit(page() - 1)">
        Previous
      </button>
      <span>Page {{ page() }} of {{ totalPages() }}</span>
      <button
        type="button"
        [disabled]="page() >= totalPages()"
        (click)="pageChange.emit(page() + 1)"
      >
        Next
      </button>
    </nav>
  `,
  styles: `
    nav {
      display: flex;
      align-items: center;
      gap: 0.75rem;
    }

    span {
      padding: 0 0.25rem;
      color: var(--muted);
      font-size: 0.875rem;
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
    }
  `,
})
export class Pager {
  readonly page = input.required<number>();
  readonly totalPages = input.required<number>();
  readonly pageChange = output<number>();
}
