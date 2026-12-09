# Tasklist — kiln

Every task for the body of work underway. `status/` is a three-deep window over this list.

## Current work: M0 — repo, CI, SDK behavior notes

- [x] T1 Repo scaffold — done when: git repo on `dev`, layout stamped, constitution filled
- [x] T2 SDK behavior notes — done when: `docs/architecture/001-sdk-file-based-apps.md` records
      measured behavior of directives, shebang, `dotnet project convert`, AOT publish of a `.cs` file,
      output paths, timings
- [x] T3 Solution skeleton — done when: `src/Kiln` (NativeAOT console) + `tests/Kiln.Tests` build and
      `dotnet test` is green with one placeholder test
- [x] T4 CI — done when: workflow builds, tests, and AOT-publishes Kiln on linux-x64, osx-arm64, win-x64
