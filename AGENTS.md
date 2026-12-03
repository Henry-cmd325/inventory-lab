# Agent rules for inventory-lab

This is an experiment of [my-factory](https://github.com/Henry-cmd325/my-factory). Follow the factory skills (the `factory` plugin, installed through `.claude/settings.json`); when a skill and this file disagree, the skill wins, and note the conflict in `EXPERIMENTS.md`.

If no `factory:*` skills are loaded (cloud sessions often do not load the plugin), read every `skills/*/SKILL.md` from https://github.com/Henry-cmd325/my-factory/tree/v0.3.0/skills (the tag in `.claude/settings.json`) before writing code, and record in `EXPERIMENTS.md` that the plugin did not load. Do the same when the skills are loaded but `claude plugin list` shows a `factory` version other than that tag (a cached cloud environment keeps the old one, inventory run 5), and record that the plugin was stale.

## Defaults

- .NET backend, AOT-first: no reflection-based code that breaks trimming or Native AOT.
- Clean Architecture + Vertical Slice Architecture; endpoints with [FastSharp](https://github.com/Henry-cmd325/FastSharp).
- The C# domain classes are the documentation. Do not write separate spec documents.
- Every slice gets property-based tests for its rules; mutation testing checks those tests.
- Everything runs in Docker: the app, the database and the tests.
- Use [Conventional Commits](https://www.conventionalcommits.org/); `CHANGELOG.md` is built from them.

## After each run

Add a row to `EXPERIMENTS.md` with the measured results, including the number of human corrections.
