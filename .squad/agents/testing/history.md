# History — Testing

> Learnings and context accumulated from working on InboxHero.

## Learnings

### 2026-04-18 — Unlayer image library regression

- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.ts` must not import `MatDialogModule` just to call `MatDialog.open(...)`; the dialog component owns the dialog module, and the extra opener import is what triggered the `_Location` circular dependency in this flow.
- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.spec.ts` is the focused regression guard: override the heavy `EmailEditorModule`, create the real component with `TestBed`, call `openImageLibrary()`, then verify the `/templates/images?page=1&pageSize=12` request and the rendered dialog title through `OverlayContainer`.
- The image picker dialog still loads data immediately from `src/Web/InboxHero.Web/src/app/features/templates/editor/image-library-dialog/image-library-dialog.component.ts`, so the safest regression test covers both "dialog opens" and "initial image list request succeeds" in one path.
