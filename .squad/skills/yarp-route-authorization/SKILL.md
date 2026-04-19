---
name: "yarp-route-authorization"
description: "Mix public and protected proxy routes safely in InboxHero's ApiGateway."
domain: "backend"
confidence: "high"
source: "observed"
---

## Context

Use this when a proxied endpoint should be anonymous at the gateway even though most ApiGateway traffic is authenticated.

## Patterns

- Do not rely on backend `AllowAnonymous()` alone when the request first passes through YARP.
- Avoid global `app.MapReverseProxy().RequireAuthorization()` when the gateway must expose any public route.
- Put auth on each YARP route with `AuthorizationPolicy`.
  - Use `AuthorizationPolicy: "Default"` for protected APIs.
  - Use `AuthorizationPolicy: "Anonymous"` for intentionally public routes.
- Keep the backend endpoint explicit too: public asset endpoints should still call `.AllowAnonymous()` and avoid tenant resolution from JWT headers.

## Example

```csharp
// Program.cs
app.MapReverseProxy();
```

```json
{
  "ReverseProxy": {
    "Routes": {
      "templates-route": {
        "Match": { "Path": "/api/templates/{**catch-all}" },
        "AuthorizationPolicy": "Default"
      },
      "images-route": {
        "Match": { "Path": "/api/images/{**catch-all}" },
        "AuthorizationPolicy": "Anonymous"
      }
    }
  }
}
```

## Anti-Patterns

- Adding `RequireAuthorization()` to the whole proxy and expecting backend `AllowAnonymous()` to punch through it.
- Moving public image serving under authenticated management routes like `/api/templates/images`.
- Assuming browser image requests or email clients will send SPA bearer tokens.
