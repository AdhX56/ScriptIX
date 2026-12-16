## Summary

<!-- What does this change do, and why? Link the issue it resolves. -->

## Type of change

- [ ] Bug fix
- [ ] New feature
- [ ] Documentation
- [ ] Build, test or release tooling

## Verification

- [ ] `dotnet build ScriptIX.sln -c Release` passes with no warnings
- [ ] Import tests pass (`tests/ScriptIX.ImportTests`)
- [ ] Shell suite passes (`tests/shell/run-all.sh`) when the runtime, the `scriptix` command or the packages changed
- [ ] Generated scripts remain POSIX `sh` and AIX-compatible (no bash-only syntax)

## Documentation

- [ ] `CHANGELOG.md` updated under **Unreleased**
- [ ] User documentation updated (`docs/`) where behaviour changed
