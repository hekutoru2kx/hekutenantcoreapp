import { DestroyRef } from '@angular/core';
import { Subject, throwError } from 'rxjs';
import { LatestRequest } from './latest-request';

// Minimal DestroyRef stand-in so the helper can be exercised without a component.
class FakeDestroyRef implements DestroyRef {
  private callbacks: (() => void)[] = [];
  destroyed = false;
  onDestroy(callback: () => void): () => void {
    this.callbacks.push(callback);
    return () => (this.callbacks = this.callbacks.filter((c) => c !== callback));
  }
  destroy(): void {
    this.destroyed = true;
    this.callbacks.forEach((c) => c());
  }
}

describe('LatestRequest', () => {
  let destroyRef: FakeDestroyRef;
  let latest: LatestRequest;

  beforeEach(() => {
    destroyRef = new FakeDestroyRef();
    latest = new LatestRequest(destroyRef);
  });

  it('delivers the result of a single request', () => {
    const response = new Subject<string>();
    const results: string[] = [];

    latest.run(response, { next: (v) => results.push(v) });
    response.next('ana');

    expect(results).toEqual(['ana']);
  });

  it('ignores an older response that arrives after a newer request started', () => {
    const older = new Subject<string>();
    const newer = new Subject<string>();
    const results: string[] = [];

    latest.run(older, { next: (v) => results.push(v) });
    latest.run(newer, { next: (v) => results.push(v) });

    newer.next('anabel');
    older.next('ana'); // slow, stale response lands last

    expect(results).toEqual(['anabel']);
  });

  it('unsubscribes from (cancels) the superseded request', () => {
    const older = new Subject<string>();

    latest.run(older, {});
    expect(older.observed).toBe(true);

    latest.run(new Subject<string>(), {});
    expect(older.observed).toBe(false);
  });

  it('reports an error and keeps working for the next request', () => {
    const errors: unknown[] = [];
    const results: string[] = [];

    latest.run(throwError(() => 'boom'), { error: (e) => errors.push(e) });

    const next = new Subject<string>();
    latest.run(next, { next: (v) => results.push(v) });
    next.next('ok');

    expect(errors).toEqual(['boom']);
    expect(results).toEqual(['ok']);
  });

  it('stops delivering once the owner is destroyed', () => {
    const response = new Subject<string>();
    const results: string[] = [];

    latest.run(response, { next: (v) => results.push(v) });
    destroyRef.destroy();
    response.next('late');

    expect(results).toEqual([]);
    expect(response.observed).toBe(false);
  });
});
