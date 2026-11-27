import { DestroyRef, WritableSignal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { of } from 'rxjs';

export function bindRouteIdAndReturnUrl(
  route: ActivatedRoute,
  destroyRef: DestroyRef,
  returnUrl: WritableSignal<string | null>,
  onIdChange: (id: string) => void
): void {
  const queryParamMap$ =
    route.queryParamMap ??
    of(route.snapshot?.queryParamMap ?? { get: () => null });
  queryParamMap$.pipe(takeUntilDestroyed(destroyRef)).subscribe(qParams => {
    const rawReturn = qParams.get('returnUrl');
    returnUrl.set(rawReturn && rawReturn.startsWith('/') && !rawReturn.startsWith('//') ? rawReturn : null);
  });

  const paramMap$ = route.paramMap ?? of(route.snapshot.paramMap);
  paramMap$.pipe(takeUntilDestroyed(destroyRef)).subscribe(params => {
    onIdChange(params.get('id') ?? '');
  });
}

export function navigateBackOrDefault(
  router: Router,
  returnUrl: string | null,
  fallbackCommands: string[]
): void {
  if (returnUrl) {
    void router.navigateByUrl(returnUrl);
    return;
  }

  void router.navigate(fallbackCommands);
}
