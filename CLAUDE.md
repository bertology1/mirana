# Working on Game Atlas

## Versions
- Every build must have a higher version than the one before it, even for a small change. CI does this: the
  "Stamp the build version" steps in `.github/workflows/ci.yml` set `<major>.<minor>.<run number>.0`. Never remove
  those steps or build a package without them.
- Raise the minor in `src/GameAtlas.App/Package.appxmanifest` for a feature release, and update "What's new" in
  `docs/store-submission.md`.

## Test builds
- Every test link comes with "What's in this build": the version number (from the CI log line "Build version:")
  and, for each change, what to open on the device and what to look for, written as steps a tester can follow
  with the controller. Include fixes as well as new features, and say which changes are not visible.
- Keep the same list in `docs/test-build-notes.md`; CI copies it into the GameAtlas-test-x64 artifact as
  `WHATS-NEW.md`, so it travels with the build.
- The first check is always: Settings › System › About Game Atlas shows the build's version. If it shows an older one,
  the install didn't take.
- Give two links from the same CI run: the test build (GameAtlas-test-x64) and the release package for the
  Microsoft Store (GameAtlas-store-upload, the .msixupload). If the test passes, that same build is the one released.

## Bug reports
- When the user reports a bug, note it in `docs/reported-bugs.md` (date, what they saw, the build) and reply that it's
  noted. Don't investigate or fix it then. Bugs are logged as issues later, when the user asks, and worked on in bulk
  with the other open items.
