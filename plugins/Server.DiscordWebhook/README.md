# Discord webhooks

A separate administrator-only page at **`/Plugins/DiscordWebhooks`**, linked under
**Settings > Integrations > Discord webhooks**. This plugin receives LANCommander's
published server events, selects its own enabled subscriptions, and sends
Discord-compatible messages. It does not replace the event transport, poll for
events, or modify the built-in generic webhook settings, subscriptions or UI.

## Requirements and installation

Requires **LANCommander Server 2.2.0-beta.4 or later** and .NET 10. Compiled and
loader-tested against published `LANCommander.SDK`, `LANCommander.Server.Plugins`
and `LANCommander.Server.UI` **2.2.0-beta.4**, corresponding to upstream source
`675befe0673c03aded2b45995694661ce454ba95`. A compile-time package restore does
not upgrade the host. Newer hosts are not live-tested.

The package and assembly identity is
`LANCommander.Community.Server.DiscordWebhook`; its stable plugin ID is
`io.github.lancommander.community.discordwebhook`. The independent version is
**0.1.1**; this does not imply it has been published.
Package types are `LANCommander.Plugin` and `LANCommander.Plugin.Server`.
Project filenames provide the SDK-default assembly, namespace and package
identities. Shared `plugins/Directory.Build.props` reads this component's
`version.txt` for both the installable project and its non-packable tests.
Only the plugin DLL is bundled; host/framework dependencies are never bundled.
No Discord SDK, bot account or bot token is required.

Build the local `.nupkg` with the validation command below. Install an
authorized published package through LANCommander's server plugin management,
or extract the contents of `lib/net10.0` from the locally built package to a
dedicated server `Plugins` subdirectory while the host is stopped. Restart
the server for discovery. Do not copy test output or host dependency DLLs.
This PR does not publish a package, create release tags, or install anything.

## Management

Sign in as a LANCommander administrator and open **Settings > Integrations > Discord webhooks**.
The host page access attribute, navigation policy and every administration
service operation require the host's administrator policy. There are no
unauthenticated plugin HTTP endpoints.

The pages follow LANCommander's built-in webhook settings layout: a
subscription table with a per-row actions menu (**Edit**, **Send test**,
**Deliveries**, **Delete**), and a per-subscription editor with **General** and
**Deliveries** sections (`/Plugins/DiscordWebhooks/{id}/General` and
`/Plugins/DiscordWebhooks/{id}/Deliveries`). Every routed page requires the
administrator policy.

Choose **Add subscription**, then supply:

- A name (1-100 characters) and an incoming Discord webhook URL.
- One or more exact event types from the published host event catalogue.
- Enabled/disabled state, optional fixed message content (up to 1,000 characters),
  timeout (1-30 seconds, default 10), and total attempt budget (1-5, default 3).
- **Friendly event message**, enabled by default for new subscriptions, adds a
  readable message inside the embed. Leave its template blank for event-specific
  defaults, or supply a custom template using the tokens below. Existing
  subscriptions keep their original metadata-only embed until explicitly enabled.

Use **Save** in the page header to create or update; **Discard** reverts
unsaved changes. Editing shows a blank password
field, never the existing URL; leave it blank to preserve the saved credential.
Saving cancels pending/in-flight records for that subscription so old queued
events do not unexpectedly use changed destinations or settings. An HTTP
request already sent cannot be recalled. Concurrent edits/deletes are rejected
using revision checks rather than silently overwriting another administrator.
Delete requires confirmation and removes the subscription and its history.

**Preview message** in General renders the unsaved template with example names
for the selected **Preview and test event**, without saving, sending, or looking
up real resources. The preview is plain text, showing Discord formatting escapes;
refresh it after editing. **Save and send test** saves the form and explicitly
queues the selected event with the same example names. **Send test** in the row
menu or Deliveries page still queues the synthetic `server.webhook.test` event.
Every test goes only to that enabled subscription regardless of its event filter.
Tests do not change host resources, but **do send a real Discord message** on a
running installation. Repository tests never invoke real Discord endpoints.
Refresh the Deliveries page to see pending, in-flight, canceled, delivered, failed or
secret-unavailable status, attempts, last outcome, HTTP code and next retry.
Receiver text, exception messages and webhook URLs never appear in history.

## Messages and endpoint safety

Messages contain optional fixed content and an embed with the event type,
target type/ID, status, UTC timestamp and event ID. Friendly messages add a
templated embed description, for example **Halo was added to the server**,
**Arena has started**, or **Aaron launched Halo**. Fixed content above the embed
is unchanged and does not expand tokens.

| Token | Value |
| --- | --- |
| `{game.title}` | Game target's title, or a game server's associated game title |
| `{user.name}` | Target username for user events; otherwise the actor's username, when supplied |
| `{server.name}` | Game server target's name |
| `{resource.name}` | Target game title, username, server name, tool name or redistributable name |
| `{event.type}` | Exact event key |
| `{event.status}` | Event status |
| `{event.time}` | UTC occurrence time (ISO 8601) |
| `{target.id}` | Target GUID |

Templates accept up to 1,000 characters and 20 token occurrences. Unknown tokens
and unmatched braces are rejected without echoing the template. Use `{{` and `}}`
for literal braces. A single custom template applies to every selected event;
use separate subscriptions when different event types need different custom
messages. Blank templates choose defaults for all current catalogue events,
including account sign-ins, installs, saves, issues, matches and play-session ends.
Administrators may use Discord formatting in the template itself.

Names come only from the host's read-only `IGameProvider`, `IUserDirectory`,
`IServerProvider`, `IToolProvider` and `IRedistributableProvider` contracts, in a
fresh service scope. No server implementation assemblies, reflection, private
database access or authenticated HTTP loopback are required. The name lookup
contracts and event mappings were checked against LANCommander **2.2.1** source
`629dc91b445b9d54525d42c044f850f64d85eda4`; they are also available on the pinned
beta.4 baseline. Names are read when consuming an event, not necessarily when it
occurred. Deleted/missing or inapplicable resources become **Unknown game**,
**Unknown player**, **Unknown server**, or **Unknown resource**. Deleted-event
payload snapshots are deliberately not used to recover names. Lookup errors
propagate rather than masquerading as missing records; the host can drop that
event as described below.

| Notification | Published host event and limitation |
| --- | --- |
| Game added | `server.game.created`; requires a host action that publishes game creation |
| Game server started/stopped | `server.game_server.started` / `.stopped`; managed game-server status transitions, not LANCommander process startup |
| Player launched/closed game | `launcher.game.play.started` / `.ended`; host play-session tracking, not arbitrary launches outside LANCommander; a timed-out session can also end |
| Installs and uninstalls | `launcher.game.install.completed`, `.install.failed`, `.uninstall.completed`; requires the launcher's report |
| Users, archives, saves, issues and matches | Published catalogue events; actor names are available only when the host includes an actor ID |

Resolved names are treated as untrusted: Discord markdown punctuation is escaped,
mention/link syntax is neutralized, control/directional formatting characters are
removed, and each expansion is capped at 128 UTF-16 units including escaping
(long values end with `...`). Together with the template/token limits this keeps
descriptions within Discord's 4,096-character limit. Rendering is single-pass:
names cannot inject additional tokens. Accepted messages are rendered and
persisted once; retries and restarts do not re-resolve or change names.

Only the selected tokens are forwarded, not arbitrary host payloads, actor GUIDs,
email addresses, issue descriptions, server arguments, credentials or other
free-form fields. **Friendly messages intentionally share game titles, player
usernames and server/resource names with Discord.** Administrators must consider
those names, target IDs, event types/times, status and fixed/template text
sensitive when choosing a channel.
All Discord mention parsing is disabled, including user, role and everyone
mentions. JSON serialization is applied after template rendering.

Only canonical HTTPS incoming webhook URLs on `discord.com` or `discordapp.com`
are accepted, at `/api/webhooks/{id}/{token}` or
`/api/v10/webhooks/{id}/{token}`. Queries, fragments, credentials, custom ports,
encoded/normalized paths and arbitrary hosts are rejected without echoing input.
The client adds controlled `wait=true` for server-confirmed message creation.
Forum/media thread destinations, attachments, avatars, components, arbitrary
JSON and arbitrary payload-field templates are not supported.

The reusable payload serializer enforces Discord's content (2,000), embed count
(10), title/author (256), description (4,096), footer (2,048), field count (25),
field name/value (256/1,024) and combined embed text (6,000) limits. It rejects
oversized messages rather than truncating, using conservative UTF-16 lengths.
The UI deliberately exposes a smaller, predictable message shape.

URLs are protected with the host's ASP.NET Core data-protection provider and a
plugin-specific purpose; they are not returned to the browser. The URL input is
cleared after submission, including validation failure. The default HTTP handler
disables redirects, cookies, proxies and trace-header propagation; no
HTTP-client-factory request logger is used. HTTP status and fixed classifications
are recorded, not bodies/reason phrases or exception text.
Host-installed HTTP tracing/profilers can still observe URLs: disable or redact
webhook paths in that instrumentation. Restrict outbound access and plugin Data
directory permissions at the OS/container level. Discord execution tokens are
credentials; never put them in logs, examples, fixed message content or commits.

## Delivery guarantees and limits

The public beta.4
[`IServerEventConsumer`](https://github.com/LANCommander/LANCommander/blob/675befe0673c03aded2b45995694661ce454ba95/LANCommander.Server.Plugins/Messaging/ServerEventContracts.cs)
receives every event independently of built-in webhook filters. The plugin
filters that stream; it does not duplicate host event publication.
The host's default Rebus transport is in-memory, and the host dispatcher logs
and drops consumer failures. **Events may be lost before plugin receipt or if
enqueue fails.** The built-in generic webhook outbox does not replay events to
this plugin. There is no claim of end-to-end guaranteed delivery.

Once queued and committed locally, work survives normal host restarts.
A single worker claims and persists each attempt before HTTP. Interrupted
attempts consume budget and are recovered after their saved timeout lease
expires; the final interrupted attempt is marked failed rather than sent again.
Caller/host cancellation propagates. Crashes, timeouts or failed result commits
after Discord accepted a message can lead to duplicates. Delivery is not
exactly-once or ordered. Event-ID deduplication covers only retained entries.

2xx is delivered; HTTP 408/5xx, network errors and timeouts retry within the
attempt budget with 5/10/20/40-second backoff (maximum 60 seconds).
Other HTTP failures, including redirects, 400, 401 and deleted webhooks, fail
without retry. Missing data-protection keys produce `SecretUnavailable`.
HTTP 429 honors the greater valid `Retry-After` header (seconds/date) and JSON
`retry_after` (fractional seconds); invalid/missing delay uses 60 seconds.
The bounded 4-KiB response parser never exposes receiver content. The entire
plugin pauses conservatively after any 429, so even global limits are respected
across subscriptions and restarts. The worker starts at most one attempt each
second; there is no hardcoded Discord route quota or cross-process rate broker.

Storage is one atomic JSON-replacement file in **`PluginContext.DataDirectory`**,
with an exclusive lifetime lock, serialized operations and disk flush before
replacement. Limits are 32 subscriptions, 256 pending/in-flight deliveries,
128 retained terminal entries and 4 MiB total state. Capacity overflow rejects
the new event atomically (without evicting accepted work), records a persistent
warning and logs a credential-free error. That warning describes past loss and
remains until operator repair. Invalid/unreadable state is an explicit error,
never reset to empty. Mutable state is never stored in the install directory.

This is **single-server local storage**, not a clustered outbox. Do not share its
Data directory across processes or network filesystems. When scaling the host,
Rebus consumers may run on different instances and local subscriptions/queues
are not synchronized. Keep one receiving instance for this plugin.
Back up the plugin Data directory **and the host's persistent data-protection
key ring** before upgrades. Losing keys prevents decrypting saved URLs; edit
and resupply credentials to recover. Preserve Data during upgrades.
Old state without templates is read without a migration and remains metadata-only.
New saves add a `MessageTemplate` property; older plugin builds reject unknown
state properties, so downgrading requires restoring the matching pre-upgrade
Data backup, not opening newer state with an old build.
Storage/permission failures require operator repair; do not delete state as an
automatic recovery. A process/power failure can have an ambiguous final commit.

## Validation and release

Requires .NET 10 SDK and PowerShell 7:

```powershell
dotnet test .\plugins\Server.DiscordWebhook\tests\LANCommander.Community.Server.DiscordWebhook.Tests\LANCommander.Community.Server.DiscordWebhook.Tests.csproj -c Release --nologo
pwsh .\eng\Test-ReleaseSelection.ps1
pwsh .\eng\Test-Repository.ps1
pwsh .\eng\Validate-VersionBump.ps1 -BaseRef origin/main
pwsh .\eng\Validate-Plugin.ps1 -Plugin Server.DiscordWebhook -OutputDirectory .\artifacts\validation-discord-new
```

Use a fresh output directory. Validation runs unit/integration/rendered UI tests,
NuGet metadata/private-only inventory checks and shared-host-type discovery
against the DLL extracted from the package. All HTTP tests use in-process fake
handlers and synthetic credentials. These are not live LANCommander install,
browser screenshots, real Discord delivery or live-host upgrade tests.
The same tests can be run with `-p:LANCommanderPackageVersion=2.2.1` to check the
stable host contracts without changing the branch's pinned baseline.

CI and the independent registry/release selection include `Server.DiscordWebhook`.
Registry-driven CI selects this component for its source/test changes and uploads
its checked package, checksum and manifest as a short-lived PR artifact; shared
changes conservatively select every component. See
[PR packages](../../README.md#pull-request-packages) for download requirements.
Future authorized tag format: `server-discordwebhook-v<version>`. See the child
changelog and [repository release procedure](../../RELEASES.md). No release,
package-feed publication or merge is performed by validation.
NuGet.org publication follows the repository's OIDC trusted-publishing policy;
its package allowlist must include `LANCommander.Community.Server.DiscordWebhook`
before the first authorized release. No policy or feed is configured here.

Discord references:
[execute webhook](https://docs.discord.com/developers/resources/webhook#execute-webhook),
[embed limits](https://docs.discord.com/developers/resources/message#embed-object-embed-limits),
[rate limits](https://docs.discord.com/developers/topics/rate-limits).
