# Steam Playtest livery grants

An invited tester signs into their usual QUB3 account and launches the Playtest through Steam. The server enrolls that account when Valve verifies a ticket for the configured Playtest app and the Steam ID matches the account's pilot. Existing Steam links alone do not establish eligibility.

| Universal livery | Total recorded playtime | Distinct in-game feedback receipts |
| --- | ---: | ---: |
| Flight Recorder | 10 hours | 1 |
| Sounding Line | 20 hours | 2 |
| Redshift | 30 hours | 3 |
| Night Survey | 40 hours | 4 |
| Event Horizon (legendary) | 100 hours | 10 |

Both totals apply to each tier. The server credits the linked pilot's recorded in-play time, including earlier browser and desktop sessions. Each saved Suggestion, Bug report or Balance receipt from the same account counts once, including while email delivery is pending. After enrollment, reaching either milestone triggers a check for every earned tier. Reconnects and restarts also reconcile eligible accounts.

## Equipping a livery

Open **Hangar → Cosmetics** and select a fleet livery to preview it on your current ship. Locked items show their requirements. **Equip across fleet** saves one owned livery on the QUB3 account. **Saved hull finish → Restore saved finish** removes it and reveals each ship's regular finish. The Paint tab controls the underlying body, trim and engine colors. Garden Squadron owners can select their cosmetic hull in Cosmetics too.

Other pilots see the confirmed selection in flight and in the party lineup. Preview and equip use the same ship geometry and materials. The equip command changes only the cosmetic selection, so switching liveries in flight preserves damage and equipment. Owning and wearing a livery continue after the earning period closes.

## Opening and closing grants

For the Playtest game server, set `STEAM_APP` and `QUB3_STEAM_PLAYTEST_APP_ID` to the issued **child Playtest App ID**. Use that same child app in the Steam launcher build. Configure `STEAM_PUBLISHER=1` and supply its authorized Web API publisher key in the server's `STEAM_KEY` secret. The client and server use the ticket identity `qub3`. [Valve ticket verification](https://partner.steamgames.com/doc/webapi/isteamuserauth#AuthenticateUserTicket)

The default configuration keeps earning closed. Blank, mismatched and Spacewar (480) IDs cannot open it. At the end of the test, clear `QUB3_STEAM_PLAYTEST_APP_ID` and restart the server. Existing grants stay on the QUB3 account. Leave earning closed once the cohort ends, since reopening the same cohort evaluates cumulative totals again.

Run `node test-support/run.cjs --suite=tester-liveries` for the disposable server regression. Once Valve issues the app and depot and the build is uploaded for testing, verify one real Steam launch on a staging tester account before enabling production earning.
