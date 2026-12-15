# Station command correlation (capability `station-correlation`)

Opt-in. Clients that do not negotiate it see byte-identical legacy behavior. Saves/profiles unchanged.
No protocol minor bump (stays 1.13).

## Negotiation
In `hello.protocol` add a `capabilities` array: `{"name":"qub3-native","major":1,"minor":13,"capabilities":["station-correlation"]}`.
Requires minor >= 2 (`hub-services`). The server confirms by appending `"station-correlation"` as the LAST entry of
`protocol.features` in the accepted hello reply. If it is absent from `features`, do not send `cid`.

## Request
Attach `cid` to any station command: `starter buy upgrade lo mount craft fit sell refine postBook postOrder workshopItem equipLivery project license`
(the server's `serviceOperations`). `cid` is either a string of 1-32 chars from `[A-Za-z0-9_.:-]` or an integer
0..2147483647. Pick one unique per in-flight command.

## Replies
- Every frame the server sends to this connection while handling the command is the same frame as before plus `"cid": <id>`
  (`note`, `prof`, `cg`, `orderBook`, `liveryEquipped`, market updates flushed to you during handling, ...).
- After the handler finishes, always exactly one terminator: `{"t":"cdone","cid":<id>}`. It is sent even when the command
  was silently ignored, rejected (insufficient credits, not docked, bad seq: the error `note` carries `cid` too) or the
  server handler threw (`{"t":"cdone","cid":<id>,"err":true}`).
- Treat `cdone` as the terminal reply: the command is resolved (outcome = the preceding `cid`-tagged frames; a `note`
  is the human message, `prof`/`cg` the new state). Unlock the station on `cdone`.
- Frames from other pilots' commands or background market flushes carry no `cid`.

## Error cases
- Missing/invalid `cid` on a station command while negotiated: command is NOT executed; server replies one
  `{"t":"note","msg":"Station command needs a valid command id.","err":"bad-cid","op":"<t>"}` (no `cid`, no `cdone`).
- Not docked at the Hub: `note` "Dock on the Hub ring..." with `cid`, then `cdone`.
- Non-station ops (ping, chat, flight, matches) never carry `cid` and never get `cdone`.
- `cid` sent without the negotiated capability is ignored.
