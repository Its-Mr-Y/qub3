# Remote motion and eligible-owner prediction checks

These offline projects compile **all actual installed Core sources**, with no
source overrides or copied Core implementations. They do not run Unity or open a
socket. The fixture's connected/ready/playing assignments are explicit test
scaffolding, not transport, authentication or voxel-download acceptance.

From the checkout root, with Node24, .NET8 and dependencies installed:

```sh
node tests/RemoteMotionChecks/tools/remote-motion-oracle.cjs
dotnet build tests/RemoteMotionChecks/RemoteMotionCoreCompile.csproj
dotnet run --project tests/RemoteMotionChecks/RemoteMotionChecks.csproj
```

The oracle pins and executes the original browser `interp`, owner lookup and
`applyCmd` with original shared rules and Three r187. It verifies the recorded
fixture by default and has **no write switch**. Fifteen interpolation cases cover
unrounded time, arrival order, duplicates, extrapolation cap, quaternion branches
and the native sixteen-sample bound. C# checks also cover latest unknown metadata,
typed flags, cloak/unhide, life/spawn/actor identity, generation/world/MID,
clock policy and five original-source eligible-owner forward/replay outcomes.

The existing six owner-unresolved skill-flight cases remain explicitly blocked;
these separate scoped fixtures do not retroactively accept them. The standalone
netstandard2.1 project checks the actual Core compatibility profile; it is not a
Unity player or Windows/console build.

See [the runtime contract](../../native/parity/REMOTE-MOTION-CONTRACT.md) for
frame ordering and safety differences from the browser on unknown data. Real
Editor/player/physical-GPU, jitter/loss and pixel acceptance are separate gates.

Normal NuGet restore supplies Newtonsoft.Json13.0.3 on a fresh machine. The local
offline receipts used an external cache-only NuGet configuration; no repository
configuration disables package sources or requires a pre-populated developer cache.
