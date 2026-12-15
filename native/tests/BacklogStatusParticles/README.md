# Bounded status particle source checks

The .NET8 project compiles the **real** C#9 `MathD.cs` + `SourceStatusParticlePolicy.cs`, and runs 25 small deterministic assertions. It does not compile UnityEngine/Unity renderer or exercise a Unity player. `source-oracle.cjs` pins the browser rates/distributions/drag/cap to the actual `public/_partA.js` and `public/_partB.js` source in this checkout; it also pins the scoped native policy and opaque grouped-mesh intent. It does not assert pixel or runtime acceptance.

Run with the installed local toolchains, no fixture or Editor:

```bash
python3 '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py' "$DOTNET" run --project native/tests/BacklogStatusParticles/BacklogStatusParticles.csproj -c Release -p:UseSharedCompilation=false -p:MaxCpuCount=1
node native/tests/BacklogStatusParticles/source-oracle.cjs
```

The leaf intentionally remains unwired: `UPORT-HOST-INTEGRATION.patch` under this task's board activation is a proposal only. Own authoritative `s.pos` snapshots and remote skill timers are not exposed by the pinned Core; do not fill absent fields with invented values.
