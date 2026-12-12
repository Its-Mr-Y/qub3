# Received combat audio checks — actual installed Core

See the [bounded contract](../../native/parity/COMBAT-AUDIO-CONTRACT.md).
From the repository root:

```sh
node tests/CombatAudioChecks/tools/combat-audio-source-oracle.cjs
dotnet run --project tests/CombatAudioChecks/CombatAudioEventChecks.csproj
dotnet run --project tests/CombatAudioChecks/CombatAudioSoundChecks.csproj
```

The tests compile all installed native Core files. No copied replacement Game,
Flight or validator is used. Session.Incoming/Pump connection scaffolding is
explicitly offline, not real auth/socket acceptance. The original JS is executed
and hashed; default verification never rewrites fixtures. Dry sine/parameter
checks are not rendered browser WebAudio PCM or native callback acceptance.
Actual-player verification requires process exit0 plus **both fresh independent
combat and isolated source callback receipts**, using
`native/tools/verify-combat-audio-receipts.py`; no Play()-only pass.
