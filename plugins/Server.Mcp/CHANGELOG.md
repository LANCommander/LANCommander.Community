# Changelog

## 0.3.0

- Authenticate MCP clients with LANCommander 2.2 personal access tokens. The setup
  page now links to **Profile > Access Tokens** and explains creating an
  administrator-owned token scoped to the Mcp plugin (`plugin:Mcp`), which the
  host validates, scopes and lets you revoke.
- Remove the temporary password-based token workaround: the page no longer
  collects credentials, calls `/api/Auth/Login`, replaces the account's refresh
  token, or holds/copies token secrets.

## 0.2.6

- Refactored the MCP class structure so that we group tools by the area of LANCommander they are for.
- Refactored the test infrastructure so we have better base classes in place, and reduce the chance over overloading a single test class with too much bootstrapping.

## 0.2.5

- Target the stable LANCommander 2.2.1 host packages and minimum server version.
- Preserve plugin identity, MCP endpoints, authentication and private-only packaging.

## 0.2.4

- Build-only maintenance: inherit shared compiler, package and version defaults
  from `plugins/Directory.Build.props` and derive the assembly, root namespace
  and package ID from the project filename. Package ID, assembly name, runtime
  plugin ID and host compatibility are unchanged.

## 0.2.3

- Link package/project metadata to the transferred
  `LANCommander/LANCommander.Community` repository. The canonical project,
  package and assembly name remains `LANCommander.Community.Server.Mcp`.
- Keep the published 0.2.2 package immutable; runtime plugin ID and host
  compatibility are unchanged.
- Exercise the isolated host loader and HTTP contracts against the extracted
  NuGet payload as well as local build output.

## 0.2.2

- Update host packages and minimum host version to LANCommander 2.2.0-beta.4.
- The MCP setup page now shows the endpoint derived from LANCommander's address
  and path base (with an unsaved override), and tabbed, copyable client setup
  for the GitHub Copilot app, Claude Code, Codex and general MCP clients using
  token placeholders or environment variables.
- The **Settings > Integrations > MCP** navigation entry now shows the `Plug`
  icon.

## 0.2.1

Monorepo migration release. Includes the MCP setup page and LANCommander
2.2.0-beta.3 compatibility work. Aligns package and assembly names with the
project; the semantic plugin ID is unchanged. The published `0.2.0` artifact
is not replaced.

## 0.2.0

Historical release imported from the original MCP plugin repository.
