# Sign Out Action Lives on Settings Page

**Date:** 2026-04-19  
**Status:** Decided  
**Decision Made By:** George Botezat  

## Context

The Sign Out button was initially implemented in the sidebar footer alongside the Settings link. However, this placement didn't fit the sidebar's design intent as a navigation menu.

## Decision

The Sign Out action has been relocated to the Settings page (`/settings`) as a dedicated "Session" section below the account preferences form.

## Implementation

### Removed from Sidebar
- **File:** `src/Web/InboxHero.Web/src/app/shared/components/sidebar/sidebar.component.html`
  - Removed the Sign Out button from the footer nav list
- **File:** `src/Web/InboxHero.Web/src/app/shared/components/sidebar/sidebar.component.ts`
  - Removed `signOut()` method and `AuthService` injection
- **File:** `src/Web/InboxHero.Web/src/app/shared/components/sidebar/sidebar.component.scss`
  - Removed `.sign-out-item` styles

### Added to Settings Page
- **File:** `src/Web/InboxHero.Web/src/app/features/settings/settings.component.html`
  - Added a second `mat-card` with title "Session" containing the Sign Out button
  - Button uses `mat-stroked-button color="warn"` with `logout` icon
- **File:** `src/Web/InboxHero.Web/src/app/features/settings/settings.component.ts`
  - Injected `AuthService` from `../../core/auth/auth.service`
  - Added `signOut()` method that calls `this.authService.logout()`
  - Added `MatIconModule` to imports
- **File:** `src/Web/InboxHero.Web/src/app/features/settings/settings.component.scss`
  - Added styles for `.session-card`, `.section-title`, `.section-description`, and `.session-actions`

## Rationale

- **Design Consistency:** Sidebar is reserved for navigation links only
- **User Expectations:** Account-related actions (including session management) are typically found in Settings
- **Reduced Clutter:** Keeps the sidebar clean and focused on navigation
- **Discoverability:** Users naturally look for sign out in Settings/Account sections

## Consequences

- Users must navigate to Settings to sign out (one additional click vs. sidebar)
- Sidebar is now purely navigational with no action buttons
- Settings page becomes the central hub for all account-related actions

## Future Considerations

If additional account actions are added (e.g., "Delete Account", "Export Data"), they should also be placed on the Settings page, potentially as separate cards or sections.
