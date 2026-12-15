# Scoped contextual controls proof

`original-oracle.cjs` executes the actual `_partB.js` controlsHUD/CTLMAP and `_partC.js` original bindings/labels/held-state snippets with disposable, inert DOM objects. It writes `oracle.json` for the compiled `ContextControlLegend` and pinned `SourceControlLabels`/`NativeInputOptions` comparison. Run:

```sh
node native/tests/BacklogContextControls/original-oracle.cjs
python3 '<lead-output>/run-limited.py' "$DOTNET" run --project native/tests/BacklogContextControls/BacklogContextControls.csproj -c Release -p:UseSharedCompilation=false -p:MaxCpuCount=1 -- native/tests/BacklogContextControls/oracle.json
```

The renderer syntax can be compiled using the separately isolated `RendererCompile.csproj`, genuine Unity 6000.0.62f1 managed Core/IMGUI references, and a *test-only* NativeFonts stub. The renderer is **not** wired into the host by this leaf. No Unity Editor/player, physical display/controller/IMGUI layout, screen capture, server or production tests. The exact owner patch is output-only `UPORT-HOST-INTEGRATION.patch`; `git apply --check` verifies it applies to the source parent, not that the host compiles/renders. The build owner must review and integrate the patch before counting feature coverage.
