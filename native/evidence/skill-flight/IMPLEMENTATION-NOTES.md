# Phase2 local implementation notes (not full parity)

- Baseline build1 Linux player completed real skill-request and cockpit regressions;
  all485 Unity inputs matched the freeze. Two inputs were the lead's accidental
  patch backup (`Game.cs.orig` + Editor-generated meta); moved to this external
  output, not retained as project assets. Build2's freeze has483 inputs.
- First full regression2 stopped BEFORE tests because the repository's flat
  fixture staging detected duplicate `oracle.cjs` names in new Fit/SkillFlight
  tools. Fixed by distinct source filenames, not weakening the collision guard.
  Full unit3 and real-auth native-protocol3 passed on the same runtime source.
- Regression3 completed original movement/docking/reverse/270 adversarial,
  recorded/station/readouts/input/wheel and30 SkillChecks, then the new flight
  runner failed with no CLI argument. Added the documented repository-root
  default fixture path (no fixture/oracle change). Remaining tests rerun in4-tail.
- Original legacy8/11 `setSkillState` retains previous optional timers; both
  native presentation and predictor preserve that behavior. Numeric strings
  remain rejected in consumed wire fields. No remote flags author own timers.
- Known tether-owner binding remains a separate remote interpolation integration
  gate: six oracle frames are explicitly blocked, not six accepted matches.
- Real graphical fixture runs do not assert effect/hit/heal/teleport authority.
  Any pre-ACK positive local field and accepted server timer are recorded as
  separate observations. Exact source authority remains in Node.
- Independent93-assertion review reproduced same-hull equipment `lo` clearing
  accepted ACTIVE to UNKNOWN despite original setLoadout retaining timers. Surgical
  Game fix preserves same-hull received state while still clearing request edges;
  a spawn still resets. Root33-assertion regression includes this case. Draft
  attempts5–8 failed on missing synthetic match/self fixture fields, before the
  tested behavior; fixture completed using actual schema, run9 passed33. No runtime
  admission/parser guards were weakened to accommodate the incomplete test.
- Historical station exact-source verifier correctly rejected the old adapter
  hash (prior sector/combat/skill changes). Original recorded-station.json retained
  untouched. A NEW original authoritative disposable-server station recording156
  frames now records the current adapter hash and actual transactions/legacy
  profile parity. Current verifier/workflow select the new separate recording;
  old recording still exercises the historical portable replay.
- All16 actual Linux build2 hull request/timer/ACK/recovery runs passed, with
  before-ACK local positive timers independently observed for Dash/Siege/Ram/
  Harpoon. All483 Unity inputs unchanged. This is not every ability outcome or VFX.
- Build3 incorporates same-hull fix and optional development --native-skills-cockpit
  real V input/normal canopy observer before reconnect; no direct view/Game writes.
  Final build3 all16 matrix, seven Hub regressions, positive cockpit, normal combat
  and Haven traversal/recoveries are separate currently running gates.
