# History — Testing

> Learnings and context accumulated from working on InboxHero.

## Learnings

### 2026-04-18 — Unlayer image library regression

- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.ts` must not import `MatDialogModule` just to call `MatDialog.open(...)`; the dialog component owns the dialog module, and the extra opener import is what triggered the `_Location` circular dependency in this flow.
- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.spec.ts` is the focused regression guard: override the heavy `EmailEditorModule`, create the real component with `TestBed`, call `openImageLibrary()`, then verify the `/templates/images?page=1&pageSize=12` request and the rendered dialog title through `OverlayContainer`.
- The image picker dialog still loads data immediately from `src/Web/InboxHero.Web/src/app/features/templates/editor/image-library-dialog/image-library-dialog.component.ts`, so the safest regression test covers both "dialog opens" and "initial image list request succeeds" in one path.
- 2026-05-27: **Session 2026-05-27-contact-custom-properties — Contact Schema Test Suite:** Created comprehensive InboxHero.ContactManagementApi.Tests project with 51 passing unit tests covering Contact Schema feature. Test suites: ContactSchemaAggregate (domain invariants, field validation, uniqueness), FieldDefinition (regex validation with 100ms timeout, pre-validation at construction with 50ms timeout, catastrophic backtracking rejection), schema CRUD handlers (create, update, get), contact CRUD handlers (custom field validation with 3-layer pipeline: size caps unconditional, schema validation dependent on schema existence, unknown-key rejection), edge cases (empty customFields, no schema, tenant isolation, case-insensitive field matching). All tests pass with xUnit + FluentAssertions + NSubstitute. Learned: Testing the full validation pipeline (not just happy path) is critical for security features; size caps, required-field checks, and unknown-key rejection must all be verified to fire at the right times. Tenant isolation tests ensure contacts from other tenants cannot bypass schema validation via composite key queries (FindAsync([id, tenantId])).

### 2026-06-01 — Automation Journey trigger coverage

- Added a dedicated `tests/Services/InboxHero.CampaignService.Tests` project for journey execution tests with xUnit + FluentAssertions + NSubstitute.
- `ContactJourneyTriggerEventHandlerTests` now covers: (1) contact-event matching flow across multiple active journeys, (2) concurrent duplicate insert idempotency path using shared in-memory SQLite and a synchronization gate, and (3) enforcement of the `(JourneyId, ContactId)` unique constraint at persistence level.
- Learned that forcing `HasColumnType("nvarchar(max)")` on `AutomationJourney.Actions` blocked SQLite-backed integration-style tests (`near "max": syntax error`). Removing the explicit column type preserves SQL Server defaults while allowing cross-provider test execution.

📌 Team update (2026-06-02 00:00:00 UTC): Automation Journeys + EventCatalog design finalized — multiple blocking decisions resolved across domain, data, backend, devops, and testing layers
