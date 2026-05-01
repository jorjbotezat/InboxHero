# Implementation Plan: Email Personalization Engine

## Objective
Enable dynamic personalization in emails by allowing users to use standard and custom contact properties as placeholders (e.g., `{{FirstName}}`, `{{Company}}`, `{{customFields.loyaltyPoints}}`) within their email templates.

## Background & Motivation
With the introduction of custom contact properties, the next logical step is to allow those properties to be used for personalization. This increases engagement by making emails feel more relevant to the individual recipient.

## Scope & Impact
- **Email Sending Service:** Modifies the `TemplateFieldReplacer` to inject more fields into the Fluid `TemplateContext`.
- **Infrastructure:** Relies on the updated `ContactSearchDocument` (from the Contact Properties feature).
- **Frontend (Angular UI):** Enhances the Email Editor to suggest available placeholders to the user.

## Proposed Solution
1. **Extend Template Context:** Update the `Render` method in `TemplateFieldReplacer` to automatically map all properties from the `ContactSearchDocument` into the Fluid `TemplateContext`.
2. **Flatten Custom Fields:** Ensure `CustomFields` (stored as a dictionary) are accessible in Liquid syntax as `{{customFields.propertyName}}`.
3. **Property Discovery (UI):** Update the Email Editor to fetch the `ContactSchema` from the `ContactManagementApi` and display a "Merge Fields" dropdown or autocomplete.

## Implementation Steps

### 0. Branch Creation & Documentation
- Create a new git branch (e.g., `feature/email-personalization`).
- Save a copy of this implementation plan to the repository at `docs/add-email-personalization-plan.md` for offline reading.

### 1. Email Sending Service Updates
- Modify `src/Services/InboxHero.EmailSendingService/Infrastructure/TemplateFieldReplacer.cs`:
  - Add `PhoneNumber`, `Company`, and `JobTitle` to `context.SetValue`.
  - Iterate through the `contact.CustomFields` dictionary and add them to a `customFields` object in the context using `context.SetValue("customFields", contact.CustomFields)`. (Note: Fluid supports mapping dictionaries/anonymous objects).

### 2. Frontend / UI Updates (Angular)
- **Email Editor:** Update the editor component to fetch the current tenant's `ContactSchema`.
- **UI Interaction:** Add a "Personalize" button or toolbar item that shows a list of available standard and custom field names. Clicking one inserts the corresponding `{{placeholder}}` into the text editor.

### 3. Verification & Testing
- Unit tests: Verify that `TemplateFieldReplacer.Render` correctly swaps custom field placeholders.
- Integration tests: Send a test email (e.g., to Mailpit) and verify that all placeholders are replaced with actual contact data.
- UI Tests: Verify that the "Personalize" menu displays the correct fields from the schema.
