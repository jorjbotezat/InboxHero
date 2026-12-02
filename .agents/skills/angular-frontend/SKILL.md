---
name: angular-frontend
description: >-
  Guides Angular 22 frontend development in InboxHero (`src/Web/InboxHero.Web`) using
  standalone components, zoneless change detection, signals (`signal`, `computed`),
  Angular Material, shared utilities, Sonar `typescript:S9383` compliance (`void` on
  unawaited Promises), and Vitest (`@angular/build:unit-test`) unit testing. Use whenever
  creating or modifying Angular components, services, routes, dialogs, or frontend tests.
---

# InboxHero Angular Frontend Standards

Follow these conventions whenever creating or editing UI features in `src/Web/InboxHero.Web`.

## 1. Architecture & Core Stack

- **Angular 22** with **standalone components** (no `NgModule`) and **zoneless change detection** (`provideZonelessChangeDetection()` in `src/app/app.config.ts`).
- **Angular Material 22** (MDC-based components) + component-scoped **SCSS**.
- **Signals** (`signal`, `computed`) for local and derived state; RxJS 7 (`HttpClient`, `takeUntilDestroyed`) for async streams.
- **OIDC Auth** via `angular-auth-oidc-client` (`provideAuth(authConfig)` + `authInterceptor`).
- **DI via `inject()`** — never use constructor parameter injection.

### Project Layout (`src/Web/InboxHero.Web/src/app/`)

```text
src/app/
├── app.config.ts          # Global providers (zoneless, router, auth, interceptors)
├── app.routes.ts          # Root lazy routes
├── core/
│   ├── auth/              # OIDC config, AuthService, functional auth guards
│   ├── interceptors/      # apiInterceptor, authInterceptor, errorInterceptor
│   └── models/            # PaginatedResult, shared API contracts
├── features/
│   └── <feature>/
│       ├── <feature>.routes.ts
│       ├── <feature>.service.ts
│       ├── models/<feature>.model.ts
│       └── <sub-view>/<feature>-<view>.component.ts/.html/.scss
└── shared/
    ├── components/        # ConfirmDialogComponent, pagination, stat-card, sidebar, etc.
    ├── services/          # NotificationService (wraps MatSnackBar)
    └── utils/             # Shared reusable utilities (see Section 3)
```

---

## 2. Component & Template Conventions

- Always declare `standalone: true` and import only what the template uses.
- **Never import `CommonModule`** — use Angular 22 built-in control flow (`@if`, `@for`, `@switch`, `@defer`).
- Use `signal()` and `computed()` for component state; use `DestroyRef` + `takeUntilDestroyed(this.destroyRef)` for subscriptions.
- Models are TypeScript `interface` types (never classes) in `features/<name>/models/<name>.model.ts`. Never use `any` in filter/map callbacks.

```typescript
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatTableModule } from '@angular/material/table';
import { loadPaginatedIntoSignals } from '../../../shared/utils/pagination.util';
import { CampaignsService } from '../campaigns.service';
import { Campaign } from '../models/campaign.model';

@Component({
  selector: 'app-campaign-list',
  standalone: true,
  imports: [MatTableModule, MatButtonModule],
  templateUrl: './campaign-list.component.html',
  styleUrl: './campaign-list.component.scss'
})
export class CampaignListComponent implements OnInit {
  private readonly campaignsService = inject(CampaignsService);
  private readonly destroyRef = inject(DestroyRef);

  readonly campaigns = signal<Campaign[]>([]);
  readonly totalItems = signal(0);
  readonly totalPages = signal(0);
  readonly isLoading = signal(false);
  readonly hasCampaigns = computed(() => this.campaigns().length > 0);

  ngOnInit(): void {
    this.load();
  }

  private load(page = 1): void {
    loadPaginatedIntoSignals(this.campaignsService.getCampaigns(page), this.destroyRef, {
      items: this.campaigns,
      totalItems: this.totalItems,
      totalPages: this.totalPages,
      isLoading: this.isLoading
    });
  }
}
```

```html
@if (isLoading()) {
  <mat-spinner />
} @else if (!hasCampaigns()) {
  <p>No campaigns found.</p>
} @else {
  @for (campaign of campaigns(); track campaign.id) {
    <app-campaign-card [campaign]="campaign" />
  }
}
```

---

## 3. Reuse Shared Utilities (Do Not Duplicate)

Always reuse the existing utilities instead of re-implementing boilerplate:

| Utility | Path | Purpose |
| --- | --- | --- |
| `tryBeginFormSubmit` | `shared/utils/form-dialog.util.ts` | Validates a `FormGroup`, calls `markAllAsTouched()` on invalid/in-flight state, and sets `isSubmitting` signal to `true`. |
| `loadPaginatedIntoSignals` | `shared/utils/pagination.util.ts` | Subscribes to `Observable<PaginatedResult<T>>` with `takeUntilDestroyed` and populates `items`, `totalItems`, `totalPages`, and `isLoading` signals. |
| `bindRouteIdAndReturnUrl`, `navigateBackOrDefault` | `shared/utils/route-navigation.util.ts` | Safely parses `returnUrl` (preventing open redirects via `/` check and rejecting `//`), binds route `id`, and navigates back or to fallback commands. |
| `saveAndPublishTemplate`, `confirmAndUnpublishTemplate` | `features/templates/template-publish.util.ts` | Orchestrates template save+publish and confirm-dialog unpublish flows with signal cleanup and notifications. |

---

## 4. Promises, Navigation & Sonar `typescript:S9383`

- **Always prefix intentionally unawaited Promises with `void`** (Sonar rule `typescript:S9383`), especially Angular Router calls (`router.navigate(...)`, `router.navigateByUrl(...)`):

```typescript
// Correct — satisfies Sonar typescript:S9383
void this.router.navigate(['/campaigns', campaign.id]);
void this.router.navigateByUrl(returnUrl);

// Incorrect — triggers Sonar typescript:S9383
this.router.navigate(['/campaigns', campaign.id]);
```

- Prefer `navigateBackOrDefault(this.router, this.returnUrl(), ['/campaigns'])` from `shared/utils/route-navigation.util.ts` when supporting `returnUrl`.

---

## 5. HTTP Services, Interceptors & Notifications

- Services are `@Injectable({ providedIn: 'root' })` and use **relative base URLs** (e.g., `/campaigns`). `apiInterceptor` prepends `environment.apiUrl` and `authInterceptor` attaches the bearer token + `X-Tenant-Id`.
- Use `NotificationService` (`shared/services/notification.service.ts`) for success/info toasts — never inject `MatSnackBar` directly in feature components.
- **Avoid duplicate error toasts**: `errorInterceptor` already calls `NotificationService.error(...)` for failed HTTP requests and rethrows. In HTTP `error:` callbacks, only reset loading/submitting signals — do not call `notifications.error(...)` unless handling a custom non-HTTP failure.
- When using `forkJoin` for parallel requests, wrap each observable with `catchError(() => of(fallback))` so one failure does not block the rest of the view.
- Use `MatDialog` + `ConfirmDialogComponent` for all destructive confirmations.

---

## 6. Unit Testing (Vitest) & Build Verification

- Write frontend unit tests with **Vitest** via the Angular **`@angular/build:unit-test`** builder — **avoid Karma and Jasmine** for new test suites and migrate away from legacy Karma/Jasmine APIs (`jasmine.createSpyObj`, `spyOn`) in favor of Vitest (`vi.fn()`, `vi.spyOn()`, `expect(...).toHaveBeenCalled()`).
- Test components with `TestBed.configureTestingModule({ imports: [MyStandaloneComponent], providers: [provideZonelessChangeDetection(), ...] })` and services with `provideHttpClient()` + `provideHttpClientTesting()`.
- Verify the production build before committing or opening a PR:

```bash
npm --prefix src/Web/InboxHero.Web run build
```
