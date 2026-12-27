import { DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, Observer, Subject, catchError, switchMap, tap } from 'rxjs';

/**
 * Runs one request at a time and keeps only the latest: starting a new one cancels the one
 * still in flight, so a slow, older response (search "ana") can never land after a newer one
 * ("anabel") and overwrite the grid. Everything stops when the owning component is destroyed.
 *
 * Create it as a field (it needs an injection context for DestroyRef), then call run() wherever
 * the list reloads — search, paginator, sort, after a save — exactly as `.subscribe()` was used:
 *
 *   private listRequest = new LatestRequest();
 *   loadPersons(): void {
 *     this.listRequest.run(this.personService.getPersons({ ... }), { next: ..., error: ... });
 *   }
 *
 * An error is handed to the observer's `error` and swallowed, so a failed request doesn't
 * kill the pipeline and the next run() still works.
 */
export class LatestRequest {
  private readonly requests = new Subject<Observable<unknown>>();

  constructor(destroyRef: DestroyRef = inject(DestroyRef)) {
    this.requests
      .pipe(
        switchMap((request) => request.pipe(catchError(() => EMPTY))),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe();
  }

  run<T>(request: Observable<T>, observer: Partial<Observer<T>>): void {
    this.requests.next(request.pipe(tap(observer)));
  }
}
