# Releasing Kiln

Kiln publishes to nuget.org by trusted publishing: no API key exists. A `v*` tag runs `.github/workflows/release.yml`, which asks GitHub for a short-lived token.

One release is ten packages: the pointer package `Extrode.Kiln`, one NativeAOT package per RID (`Extrode.Kiln.osx-arm64`, `.osx-x64`, `.linux-arm64`, `.linux-x64`, `.linux-musl-arm64`, `.linux-musl-x64`, `.win-arm64`, `.win-x64`) and the framework-dependent `Extrode.Kiln.any`. The pointer names every RID package, so it is pushed last.

## One-time setup (done once per repository)

1. nuget.org, Trusted Publishing: policy for repository `extrode/kiln`, workflow `release.yml`, environment `packages`, pattern `Extrode.Kiln*`. A new policy must be used within 7 days to stay active.
2. GitHub: variable `NUGET_USER` (the nuget.org profile name, not an email) and environment `packages`. Add a required reviewer to the environment and limit it to `v*` tags.
3. Prove the token exchange without publishing: run `release.yml` by hand (workflow_dispatch). Its `verify-trusted-publishing` job fails if nuget.org issues no key.

## Each release

1. Set `<Version>` in `Directory.Build.props`.
2. Move `CHANGELOG.md` `[Unreleased]` under the new version.
3. Check a target locally if it changed: `scripts/pack-tool.sh <rid|pointer>` writes to `dist/packages` and smoke-tests the result where it can run.
4. Merge to `main` and push.
5. Tag and push:

   ```sh
   git tag v0.2.0
   git push origin v0.2.0
   ```

6. The workflow runs CI, then packs every target on its own runner (Alpine in a pinned container for the musl RIDs). The `release` job waits for the `packages` environment's approval, refuses if the tag does not match `<Version>` or any RID package is missing, pushes RID packages then the pointer to nuget.org and to GitHub Packages (`nuget.pkg.github.com/extrode`), each with `--skip-duplicate`, and creates a GitHub release with the packages attached (prerelease for `0.x` and suffixed tags).

A re-run after a partial failure skips packages already pushed and leaves an existing GitHub release alone. Do not move a tag that already pushed packages: a re-run rebuilds, and the version would then mix packages from two commits. Bump the version instead.
