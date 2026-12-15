# Native typography and presentation continuation — bounded contract

This continuation preserves the reviewed game/source baseline `2b67c77bc6be24b82cf0e39433f7974e25cbb277`, Node authority and native protocol1.2. No server, flight physics, account, progression, transport or original voxel geometry changes. It is **not full feature or pixel parity**.

## Implemented

- Native imported **Chakra Petch400/500/600** and **Oxanium600/800** faces match the families/weights requested by `public/_head.html`; cockpit canvas uses Chakra500 in `public/_cockpit.js`. Imported fonts replace native default fonts in account/flight/station/HUD/cockpit projection text, including station search/quantity/price fields.
- Five unmodified, publicly pinned upstream TTFs, exact SHA256 manifest `fixtures/font-provenance.json`; offline verifier rejects changed bytes, missing license and rewritten pins. Both original SIL OFL1.1 copyright/license texts are distributed under player `StreamingAssets/FontLicenses`, not merely kept in source.
- Whole-label builtin fallback is selected when the face lacks a UTF16 glyph. Multiline control characters do not force fallback. Font resources remain shared; fallback GUIStyle clones use weak keys, not a permanent strong-reference cache. This is **best-effort fallback**, not proof the builtin font covers every Unicode string.
- Native form labels have explicit spacing and remain inside existing scroll containers. Journey selection scrolls its actual220px preview into the measured scroll viewport; shorter viewports reduce the preview size. Controller and development activation use the same focus-scroll path. Tab changes invalidate old-page activation IDs. These are native presentation/navigation changes only, never client-side inventory or catch grants.
- Cockpit fit selection and drawing use the same word-wrapping algorithm; CRLF normalization is included. An unbroken long word follows the source's one-line behavior and clips at the render texture edge. Glyph advances are Unity metrics, not browser Canvas shaping.
- Build preflight checks all five actual Unity-imported families, native glyph metrics, ASCII/control/surrogate fallback/material-style selection and exact distribution-license bytes. Actual graphical Editor projection checks verify all five title bounds; this is not pixel-perfect baseline/kerning acceptance.

## Provenance / limits

Chakra: public `google/fonts` commit `4febb7aee8aa924ee197e5d6e47365ea4bbb1426`. Static Oxanium: author upstream `sevmeyer/oxanium` commit `a8f39e0c71186190027a093e9001459410192d1e`. See exact individual URLs/hashes in the manifest. Original files are unmodified and licenses retained. Browser Google CSS may deliver different variable/subset binaries; these static Oxanium2.0 faces are **not claimed binary-, outline-, shaping- or pixel-identical to a live browser font download**. No purchase or new external runtime service is required for these OFL fonts; broader game-asset publication rights remain undecided.

Readability/font choice is not complete browser layout parity. Full HUD/combat/readouts, all screens/settings/controller text entry/accessibility, physical hardware and platform UI remain incomplete. Native mesh/texture/shader rendering remains voxel-based; changing typography does not replace the original voxel models. Source-only audits/compile tests are distinguished from real Editor/player captures in `evidence/typography/REPORT.md`.

## Reproduce

```sh
node native/tools/verify-native-fonts.cjs
node --test native/tools/verify-native-fonts.test.cjs
unity-editor -batchmode -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.ProjectionChecks.Run -logFile /tmp/qub3-font-projection.log
# Existing SoundtrackBuild.Linux now runs FontChecks as part of normal build preflight.
```

Linux development only: Windows module absent, macOS unverified, consoles require approvals/SDKs/modules/hardware/certification. No merge/deploy/upload/live-data authorization.
