# Flight and Workshop batch — December 10, 2026

Local candidate `d6634fc153` on `codex/flight-workshop-batch`, based on production commit `94f05f7`. All runtime changes are in the browser client. This candidate is ready for owner review. An official release archive requires a merge to main, green main CI and successful release packaging.

## Included in the candidate

| Change | Verified behavior |
| --- | --- |
| Controls search | Find an action by name or its current keyboard, mouse or controller binding. Results update after rebinding. Search, clearing, Escape and keyboard navigation work during flight. |
| Freecam | B toggles the camera directly from flight or the deck. The flight deck has no Freecam button. The distance readout tracks a coasting ship and switches between metres and kilometres. |
| Craftable now | The Workshop filters families and tiers by Engineering, vault inventory and Hub access. Crafting the last available recipe clears the list. The player can restore the full list with the keyboard. |
| Fish log | Haven, Drift and Black Rim show distinct species caught out of the sector total. First catches advance progress. Repeat catches and junk leave the counts intact. |
| Audio | Audio settings display the current playlist title and offer Next track. Manual and natural advances wrap, preserve volume and background mute, and use the same player across sector changes. |
| Flight inputs | Y toggles engines and holding X brakes. Custom assignments take precedence. The controller and landing-gear regression suites also passed. |
| Flight shadows | A shadow-only hull casts from the cockpit while the exterior stays hidden from the pilot. Nearby ships and asteroids cast and receive shadows away from Hub pads in standard and enhanced WebGL. The existing quality budgets and shadow preference apply. |

## Local verification

The production build and repository checks passed. The full default regression passed all 31 groups and 59 runner jobs, including 108 unit tests. The flight shadows, Esc menu, visuals, visual effects and graphics load suites also passed on the same source. The runner verified source integrity. [Full regression](<../../.test-runs/run-65Ch0J/summary.json>) · [Flight shadows](<../../.test-runs/run-0QOEG0/test-results/flight-shadows/results.json>)

Normal cockpit flight recorded 1575 moving shadow updates in the Hub and 69 in Haven, with zero missing pilot hull shadows across the gate. The shadow-specific test also checked 72 moving samples across low, medium and high quality, both camera views and both graphics modes. On/off pixel comparisons checked the shadow on an asteroid. Physical hardware coverage is limited to the local workstation. [Gate flight](<../../.test-runs/run-65Ch0J/test-results/hub-first-flight/result.json>) · [Cockpit shadow](<../../.test-runs/run-0QOEG0/test-results/flight-shadows/piloted-cockpit-true-shadow.png>)

One early integrated shadow run sampled browser frames before the pilot moved in standard rendering. The final regression measures movement over distinct shadow-map refreshes with a deadline. The pre-fix renderer failed the moving cockpit check and the revised renderer passed. [Initial integrated check](<../../.test-runs/run-yxQmx0/summary.json>)

[Workshop preview](<../../.test-runs/run-65Ch0J/test-results/station/craftable-now.png>) · [Fish collection](<../../.test-runs/run-65Ch0J/test-results/station/fish-sector-counts.png>) · [Freecam results](<../../.test-runs/run-65Ch0J/test-results/flight-qol/results.json>)

## Other next-update material

The separate teal Workshop tooltip preview awaits approval and integration. Five alternate skyboxes and two music tracks have been prepared and still need assignments, integration and in-game review. This candidate uses the existing music playlist.
