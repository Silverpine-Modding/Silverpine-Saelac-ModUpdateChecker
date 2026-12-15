# Changelog

## 1.0.2

- Draw only visible rows and reuse the filtered list, selection, and summary
  between GUI events. Search now includes component names and IDs.
- Read catalog data in one pass on a worker thread. Enforce the 2 MiB
  limit while receiving data and validate repository and release links.
- Preserve the last successful catalog, comparison, and timestamp together
  when a download or local inventory scan fails. Reopening after a failed
  first check now waits for an explicit retry.
- Fix repeated request disposal during scene cleanup and show the remaining
  cooldown before the next check.
- Flag bundles with mixed older and newer components, show requirements for
  available mods, and clear stale selection details after filters or refresh.
- Keep long warnings scrollable and show a message when no rows match.

## 1.0.1

- Fixes Check for Updates failing to open with a StartCoroutine
  NullReferenceException after Silverpine destroys the bootstrap runtime host.
- Creates the Unity request runner on demand, checks native-object validity
  before reuse, and recreates it after scene cleanup.
- Keeps cached results in managed process-lifetime state. Interrupted requests
  are aborted/disposed and can be retried without leaving the menu busy.
- Adds lifecycle regression checks including delayed cleanup of an old request.

## 1.0.0

- Optional online addon with Check for Updates in both shared mod menus.
- One public catalog request per check; local version comparison for plugins
  and preloader patcher assemblies, with obsolete replacements and release links.
- Installed/available filters, search, dependency details, unknown identities,
  newer local builds, and explicit stale-result handling after failed checks.
