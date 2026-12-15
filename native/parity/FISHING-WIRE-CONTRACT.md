# Native fishing wire 1.6 (source checkpoint, not gameplay acceptance)

Native protocol 1.6 is **opt-in**. The server advertises both `skill-requests`
and `fishing-intent` only in their negotiated minors (>=5 and >=6 respectively).
The Session constructor defaults to 1.2; selecting 1.6 requires explicit
construction. Session refuses a downgraded or incomplete 1.6 welcome before
handing it to Game. The wire-only commits remain separately tested checkpoints. This fishing branch
also installs an opt-in Game/Host fishing client; see
[Fishing client boundaries](FISHING-CLIENT-CONTRACT.md). Real Unity Editor/player
acceptance remains with the lead; a source/reference compile cannot establish playability.

Input is still the original 9/16-element command with server-controlled match
and spawn admission. With `fishing-intent`, the additional bit32 reaches the
original `fishIn` only for `32|1`, when the ship actually has `s.fb.fish` and
`M.sector` is present. A tool bit without primary, with secondary (`32|2` or
`32|1|2`), without rig or without sector strips all three tool/weapon bits
before queueing; other movement/skill bits are retained. Tool release is an
ordinary input command. Without the tool bit, existing native combat/skill
commands are unchanged. Original browser command handling is untouched.

The four newly allowed native messages are `fishx`, `fishTag`, `fishKeep` and
`fishMark`. They require exactly current numeric `mid` and `sp` before reaching
original `fishEnd`, `peachDecision`, `peachMark`. Browser message shapes remain
unchanged. Original authority still decides whether a fish is cast, hooked,
reeled, tagged or kept and exclusively owns XP, bait, cargo, ledger and save.
`fs`/`fcatch` are private server receipts; `fb` is a broadcast cue, not a
private bite; `fl` is rope presentation, not an outcome. A refused tag can be
silent or a note; `fishKeep` has no positive receipt. No new client outcome,
mining operation or catch/XP grant exists here.

Source tests compare all 0..5 welcome/masks with immutable pre-change JS,
execute actual modified sanitizer/dispatch and assert original fishing authority
methods unchanged. Disposable authenticated sockets and portable Session checks
are separately recorded in the lane handoff. Unity Editor/build/player, Unity-player casting/input/visual/audio, Windows
and consoles remain unverified by this wire-only checkpoint. The **later**
client integration implements UI/rope and Game input but does not make those
runtime/player gates pass. Disposable server socket casts
are only backend admission evidence.
