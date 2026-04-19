---
name: "standalone-dialog-launchers"
description: "Prevent Angular Material dialog injector regressions in standalone Angular features."
domain: "testing"
confidence: "high"
source: "observed"
---

## Context

Use this when a standalone Angular feature component opens a Material dialog and the real bug is a runtime injector failure rather than a missing method call.

## Patterns

- Inject `MatDialog` in the opener component, but do **not** add `MatDialogModule` to the opener `imports` unless that opener template actually uses `mat-dialog-*` directives.
- Keep `MatDialogModule` in the dialog component itself, because that template owns `mat-dialog-title`, `mat-dialog-content`, and `mat-dialog-actions`.
- For regression coverage, instantiate the real standalone opener with `TestBed`, open the dialog for real, and verify both the dialog overlay and the first HTTP request triggered by the dialog component.
- If the opener has a heavy child dependency such as `angular-email-editor`, replace it with `overrideComponent(...)` and a small stub so the regression test stays focused on dialog behavior.

## Examples

```typescript
it('opens the image library dialog without throwing', async () => {
  const fixture = TestBed.createComponent(UnlayerEditorComponent);
  fixture.detectChanges();

  httpTesting.expectOne('/templates/template-1/content').flush({ html: '', designJson: undefined });
  await fixture.whenStable();

  expect(() => fixture.componentInstance.openImageLibrary()).not.toThrow();

  httpTesting.expectOne('/templates/images?page=1&pageSize=12').flush(emptyPageResult);
  expect(overlayContainer.getContainerElement().textContent).toContain('Image Library');
});
```

- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.ts`
- `src/Web/InboxHero.Web/src/app/features/templates/editor/unlayer-editor.component.spec.ts`

## Anti-Patterns

- Importing `MatDialogModule` into an opener component that only calls `MatDialog.open(...)`.
- Replacing the regression with a spy-only test on `MatDialog.open`, which cannot catch injector crashes like `NG0200`.
- Leaving unrelated heavy feature modules in the test when `overrideComponent(...)` can replace them with a stub.
