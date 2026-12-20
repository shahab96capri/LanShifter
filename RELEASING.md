# Publishing a new version

Releases are built and published by GitHub Actions (`.github/workflows/release.yml`) when you push a version tag.
You never upload files by hand.

## Steps

1. **Set the version.** Edit `VERSION` to the new number, `MAJOR.MINOR.PATCH` (for example `1.2.0`).
   Use PATCH for fixes, MINOR for new features, MAJOR for big or incompatible changes.
2. **Write the release notes** in `.github/release-notes.md` (Markdown). They become the release description and
   are shown in LanShifter's settings panel when the update is offered. Mention the download name `LanShifter-v1.2.0-win.zip`.
3. **Commit and push** to `main`:
   ```
   git add VERSION .github/release-notes.md
   git commit -m "LanShifter 1.2.0"
   git push origin main
   ```
4. **Tag and push the tag** (the tag must be `v` + the contents of `VERSION`):
   ```
   git tag v1.2.0
   git push origin v1.2.0
   ```
   On GitHub you can do the same from **Releases › Draft a new release › Choose a tag › Create new tag v1.2.0 on main**,
   but then *don't* publish that draft yourself; just create the tag. The workflow publishes the release.
5. **Wait for the Release workflow** (Actions tab, about 5 minutes). It:
   - refuses to continue if the tag doesn't match `VERSION`;
   - checks resources, runs all tests, builds LanShifter and the updater in Release;
   - packages `LanShifter-v1.2.0-win.zip` (folder `LanShifter/` with `LanShifter.exe`, `LanShifter.exe.config`,
     `LanShifter.Updater.exe`, `LanShifter.Updater.exe.config`, `README.md`) and checks the exes carry version 1.2.0;
   - writes `LanShifter-v1.2.0-win.zip.sha256`;
   - runs the end-to-end updater test (install, restart, rollback);
   - only then publishes the GitHub release "LanShifter 1.2.0" with both files, marked as latest.

   If any step fails, nothing is published. Fix the problem, then move the tag:
   `git tag -f v1.2.0 && git push -f origin v1.2.0`.
6. **Done.** Within a day (or immediately via right-click on the key › **Check for updates**) LanShifter users are offered 1.2.0.

Never edit or replace the assets of a published release: installed copies verify the package against its
`.sha256`, and changing either breaks that. Publish a new version instead.

## Testing the updater yourself

- **Automated:** every push runs `tools/test-updater.ps1` on Windows in the Build workflow. It installs the packaged
  build into a temporary folder, runs `LanShifter.Updater.exe` against it, and checks that files are replaced, the new
  version starts and confirms, a backup is kept, `settings.ini` and other user files are untouched, and that a broken
  update (whose `LanShifter.exe` exits at once) is rolled back and the previous version restarted. Run it locally with
  `pwsh tools/package.ps1; pwsh tools/test-updater.ps1`.
- **For real, end to end:** install the current release (say 1.1.0) in a folder, then publish 1.1.1 as above (a
  one-line change and a version bump is enough). Right-click the key and press Check for updates in the panel. It should show
  "A new version is available." with the 1.1.1 notes; press **Update now** and watch it download, verify, close and
  reopen as 1.1.1 ("Update completed."). Your settings stay. The previous version is kept in
  `%LOCALAPPDATA%\LanShifter\Updates\backup`, and the updater's log is `%LOCALAPPDATA%\LanShifter\Updates\updater.log`.
- **No update:** on the newest version, Check for updates shows "You are using the latest version."
- **Network error:** disconnect from the internet and check: "GitHub couldn't be reached…"; nothing changes.
- **Interrupted download:** disconnect during "Downloading update..."; it fails with "The download was interrupted";
  pressing Try again resumes from where it stopped.
