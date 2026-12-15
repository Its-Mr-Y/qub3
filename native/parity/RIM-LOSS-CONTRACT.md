# Black Rim loss receipt — bounded native implementation

Original source: `server.js` Black Rim loss writer copies **server cargo** into
`lastRimLoss.dropped`, zeros that cargo, and counts fitted slots and bait in
`lastRimLoss.kept`. `pubProf` includes `lastRimLoss`; death sends `left` with that
profile, enters the Hub, then sends a `note` whose `loss` is that server fact.
The browser `_partA.js` `applyProf` retains it; `_partB.js` `note` replaces it
before `show('menu')`. The menu `renderRimReceipt()` hides the receipt outside
Hub or when absent and formats each entry as `n × postName(key)`, joined with
`, ` or `None`; `_market.js` `postName` resolves `NAMES2`, then `CRAFT.name`,
then the original key. Text is written as `textContent`, not HTML. Source labels
are exactly `Last Black Rim loss`, `Dropped in wreck`, `Returned with ship`.

Installed native Core accepts an **immutable** parsed presentation snapshot on
a known server loss note or an explicit `lastRimLoss` on an admitted full profile
(`welcome`/`prof`/`left`). Valid `dropped` and `kept` objects are both required;
quantities are nonnegative finite safe integers and keys safe bounded text;
malformed/unknown shapes withhold the whole receipt, including an older one
when a newer loss note supplies an invalid shape. Explicit empty objects
format `None`; absent data never does. No currency/wreck/cargo outcome or fitted
item is calculated or restored on the client. The runtime presenter resolves
names only against the installed reviewed source catalog and renders on the
native menu from the current accepted snapshot. `Game.Note` remains diagnostic,
not a receipt source; `NoticeAccepted` and `LeftAccepted` retain their original
publication/order semantics.

The receipt is visible only for a connected, welcomed, nonfatal **same pilot**,
**same transport generation**, while the accepted sector is Hub. It survives
same-pilot sector/match transitions as the browser's last loss does, but is
cleared on reconnect, disconnect/reset, new welcome without the field,
explicit server null, and sign-out (`NativeApp` releases the Game). A same-pilot
new welcome may display only the newly accepted authoritative persisted
profile receipt. Receipts never enter `Station` inventory/credits, command
serialization or local saves. Server `note` has no MID/world witness: this
implementation cannot assert a stronger same-generation ordering fact than
server channel order, so no invented scope is claimed.

Offline tests: `tests/LossReceiptChecks/README.md` (original JS writer/formatter
execution, installed-all-Core life cycle, eight mutation controls). No Unity
Editor, player, screenshots, actual Black Rim cargo loss or live service was
used by this worker. Lead still owns build/player/art/typography and actual
Black Rim loss and same-pilot cargo/fitted-module acceptance. Browser dynamic
binding labels remain a known gap: native currently only has Y/N/Enter default
labels, not accepted custom binding ingress. No guess of custom controls is
included in this receipt.
