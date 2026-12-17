import { Service } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map, timer } from 'rxjs';

// Ages are shown to the minute, so half a minute keeps them at most that far behind.
const TICK_MS = 30_000;

/** The current time as a signal, so anything derived from "now" stays current. One timer serves every reader. */
@Service()
export class Clock {
  readonly now = toSignal(timer(TICK_MS, TICK_MS).pipe(map(() => Date.now())), {
    initialValue: Date.now(),
  });
}
