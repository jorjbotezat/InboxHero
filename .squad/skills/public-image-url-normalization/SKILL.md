---
name: "public-image-url-normalization"
description: "Normalize backend-returned media paths into public absolute URLs before they leave Angular HttpClient."
domain: "frontend"
confidence: "high"
source: "observed"
---

## Context

Use this when a backend returns media metadata such as `url: "/images/{tenantId}/{imageId}"`, but the frontend later feeds that value into `<img>` tags, WYSIWYG editors, clipboard copy flows, or saved design JSON.

## Patterns

- Keep authenticated metadata operations (`GET /templates/images`, `POST /templates/images`) on `HttpClient`; let interceptors attach Bearer and tenant headers there.
- As soon as a media URL is going to be used by the browser directly, normalize it to an absolute public URL on the current API origin.
- Rewrite stale absolute hosts and raw `/images/...` paths to the current environment so saved designs survive host, port, or tunnel changes.
- Centralize the normalization in a small shared utility so the editor callback, thumbnail rendering, and clipboard/export flows stay consistent.

## Example

```typescript
const imageUrl = resolveTemplateImageUrl(image.url);
done({ progress: 100, url: imageUrl });
```

```typescript
this.dialogRef.close(resolveTemplateImageUrl(image.url));
```

## Anti-Patterns

- Passing raw `/images/...` values from an authenticated API response straight into Unlayer or `<img [src]>`.
- Assuming Angular interceptors will add auth headers to browser-managed image loads.
- Hardcoding one host rewrite (for example `localhost`) instead of normalizing image URLs generically.
