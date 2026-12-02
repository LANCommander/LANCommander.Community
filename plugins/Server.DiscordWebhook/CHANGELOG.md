# Changelog

## 0.1.1

- Rebuild the management UI to match LANCommander's webhook settings: a
  subscription table with row actions, and General/Deliveries editor pages using
  host form controls, unsaved-change tracking and confirmed delete.
- Place Discord webhooks under Settings > Integrations and add spacing below
  the subscription table.
- Add opt-in per-subscription friendly message templates, with event-specific
  defaults and allowlisted game, player and server/resource name lookups through
  published host contracts. New subscriptions enable friendly messages by default;
  existing subscriptions retain their metadata-only message shape.
- Escape and bound resolved names, keep mentions disabled, reject invalid tokens,
  preserve missing-resource fallbacks, and persist rendered messages for retries.
- Add an unsaved example preview and selected-event test delivery in General.
  Document event availability, name sharing, deleted-resource limitations and
  state downgrade requirements.

## 0.1.0

- Target the stable LANCommander 2.2.1 host packages and minimum server version.
- Remove the prerelease suffix from the plugin version.
- Preserve plugin identity, subscriptions, protected credentials and delivery state.

## 0.1.0-beta.1

- Add a separate administrator-only Discord webhook management page.
- Consume beta.4 server events with plugin-owned filters, enabled subscriptions,
  protected webhook credentials, safe message embeds and synthetic test delivery.
- Persist accepted work and bounded retries in host-preserved plugin Data storage.
  Expose delivery history, capacity warnings, secret failures and HTTP status.
- Add offline payload, transport, persistence, retry, authorization, rendered UI,
  registration and extracted-package loader tests.
- Use filename-derived project identities, shared independent version defaults,
  registry-driven CI/release routing and checked PR package artifacts.
- Document best-effort receipt, restart recovery, duplicate delivery, single-host
  storage and operational limits. Generic webhook management is unchanged.
