# Working on Game Atlas

## Versions
- Every build must have a higher version than the one before it, even for a small change. CI does this: the
  "Stamp the build version" steps in `.github/workflows/ci.yml` set `<major>.<minor>.<run number>.0`. Never remove
  those steps or build a package without them.
- Raise the minor in `src/GameAtlas.App/Package.appxmanifest` for a feature release, and update "What's new" in
  `docs/store-submission.md`.
