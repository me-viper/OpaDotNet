---
paths:
  - "CHANGELOG.md"
  - "docs/articles/migration.md"
---

# Changelog and migration guide

- Add entries to the topmost `## OpaDotNet {version}` section, under the `### {PackageName} v{version}` subsection of
  each package whose users are affected. Don't edit sections of released versions. The `release` skill finalizes
  version numbers.
- Describe what changes for users of the package, not how it's implemented. Skip refactorings, tests, CI and docs.
- Start entries with a verb: `Support`, `Implement`, `Fix`, `Remove`, `Update`. Put API, built-in and option names in
  backticks.
- Prefix changes which can break existing code or change results of existing policies with `**Breaking:**`. Prefix
  vulnerability fixes with `**Security:**` and add the advisory ID if there is one.
- If a later change amends something not released yet, update its entry instead of adding another one.
- Breaking changes to the public API or defaults which require users to change code, configuration or policies also need
  a section in `docs/articles/migration.md`: what changed, what to do and, for changed defaults, how to keep the old
  behavior. Fixes that only match OPA more closely don't.
