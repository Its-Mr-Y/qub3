# Accepted effect lifecycle regression

This test extracts the **verbatim current NativeApp presentation scope, retirement,
and mining/blast callback methods**, then compiles them against controlled session,
world and renderer ports. It does not run Unity, Game event admission, a socket,
GPU, physical input or a player. It catches first-frame feedback being cleared by
post-Pump scope synchronization, while retaining stale-world/life retirement and
optional presentation failure isolation.

Run the Node process under the shared compiler limiter with an explicit owned
output directory and DOTNET environment. The optional second argument is an exact
Git commit for a negative control. The unchanged source29 methods at e307a88
compile, then fail the first-scope assertion. Current corrected methods pass11
checks. Generated C#, NuGet config and build outputs stay in the explicit output;
no source fixtures or foreign output files are overwritten.
