QUB3 Native Windows portable client (source-only packaging workflow)

A packaging tool is not a game build, player test, parity claim, signing or
Windows dependency acceptance. Do NOT package development fixtures, player
accounts, save data or unreviewed builds. The original Node backend remains
required and authoritative; the development client is loopback-only.

Builder: provide an independently produced existing Windows64 Mono build
folder, the independent build-receipt.json with exact source commit, per-file
SHA256 inventory, unchanged input readback and successful Editor exit. From
native/packaging/windows run:

  python3 package.py --build "<finished Windows folder>" \
    --receipt "<build-receipt.json>" --output "<new path/QUB3-Portable.zip>"

The tool verifies receipts against files and excludes symbols, fails closed on
unknown files, links, suspicious content and missing dependencies. Only a
previously existing ZIP may be overwritten, using --replace explicitly. Keep
receipt + SHA256 of package output separately. An independently authored
receipt is required; a forged receipt can claim a false source commit.

On Windows, extract the ZIP into a short ordinary non-junction folder;
Windows PowerShell 5 may refuse deep paths over 260 characters. The portable
app is QUB3-Native/QUB3-Native.exe; do not run it against real accounts until
separate owner acceptance. For a per-user install (no admin), in PowerShell:

  powershell -NoProfile -File .\Install.ps1

This verifies every payload byte before and after staging and installs to
$env:LOCALAPPDATA\QUB3\NativeClient. Existing installations refuse overwrite;
explicit -ReplaceExisting replaces ONLY a validated, unmodified prior client.
Unverified extra files stop replacement. App data outside NativeClient is never
deleted. To uninstall, close the client and run the INSTALLED script:

  powershell -NoProfile -File "$env:LOCALAPPDATA\QUB3\NativeClient\Uninstall.ps1" -ConfirmRemove

Uninstall refuses modified/missing/extra files or junctions, and never deletes
other QUB3 or user data. Investigate refusal manually rather than force-delete.
Neither script downloads, updates, signs, accesses a service, builds Unity or
uses machine-wide/admin paths. Windows host/player and redistributable checks
remain independent gates; this is not a completed release.
