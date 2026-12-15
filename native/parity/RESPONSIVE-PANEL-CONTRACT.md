# Native responsive account/menu/settings panels — source-only scope

The current original `public/_head.html` bounds the browser flight menu by
`100dvh - 48px` (24px below 760px wide) and scrolls its content. This native
change keeps the existing `NativeAccountUI` sign-in, create, help, pilot-name and
password-change labels and calls intact. It limits the outer account (530×610)
and Flight Menu (480×500) to the viewport with 10px short-screen clearance,
scrolls **all** form/actions and long server menu notices within the panel,
wraps long local preview text, and brings the measured selected Resume/Reconnect/
Settings button back into view for the existing keyboard/D-pad selection. At
viewports where the old outer box fits, its original panel/area coordinates and
sizes are unchanged. Settings keeps its original 20px top/bottom inset, existing
nine preference rows, Back/Reset, wheel scroll and measured selection policy.
The source's browser layout is directional guidance, not a claim of CSS/pixel parity.

No protocol, account submission, password storage, authority, button gating,
keyboard/controller bindings or station ownership changes. `NativeHUD` scaled
instruments, `SectorNavigation`, source death/center notices, risk prompts and
`StationUI` remain independent; this does **not** repair the known supplemental
navigation/HUD center overlap at 640px or the separate station tab width.
The existing `named:false` pilot still requires browser naming via the source
`pname` route, as documented in `COCKPIT-COLLECTION-CONTRACT.md`. Native signup
pilot-name entry is not that first-login flow. No OS controller text keyboard,
physical input, Editor, player screenshot or full UI acceptance is implied.

Offline checks:

```sh
node tests/ResponsivePanelChecks/tools/responsive-panel-source.cjs
dotnet run --project tests/ResponsivePanelChecks/ResponsivePanelChecks.csproj
python3 tests/ResponsivePanelChecks/tools/responsive-panel-mutants.py <owned-scratch-dir>
```

The Node test executes **current original** browser menu/pilot-name functions
in a passive VM and checks the current source CSS height bounds, never substitutes
copied game code. The C#9 checks compile all installed Core and the actual pure
native layout helper across 640×360–1920×1080; five compiled scratch-only wrong
variants must fail. Genuine Unity6/netstandard2.1 C#9 reference compilation of
installed Core+Runtime is a separate source-level gate, **not** Editor or player.

Lead integration correction: menu row following is requested only by opening the
menu or a new keyboard/pad selection. A mouse wheel may move the selected row out
of view without automatic snap-back on every Repaint. The pure helper has an
explicit follow-selection flag; this adds a sixth compiled negative control.
This source correction still needs real IMGUI pointer/controller acceptance.
