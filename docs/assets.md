# Assets and generated resources

| Resource | Role and handling |
| --- | --- |
| `public/_garden.js` | Checked-in Garden Squadron voxel data; included; normal builds do not regenerate it |
| `fishvox.js`, `public/_fishart.js` | Procedural creatures/junk and browser artwork; included |
| `public/assets/` | Workshop/interface art; included at existing paths |
| `public/qub3menumusic.wav` | Menu music, about 36.5 MB; one canonical copy included |
| `public/qub3spacemusic.wav` | Flight music, about 29.6 MB; one canonical copy included |
| `public/_client.js`, `public/index.html` | Generated outputs; included for test baseline; rebuild with `node build.cjs` |
| `art/creatures/` | Local creation/reference resources; retained locally, omitted from runnable review copy |
| Completed test-run music copies | Redundant fixture inputs; removable after exact hash comparison |

Optional regeneration helpers are under `tools/assets/`; see [tooling](../tools/README.md).

This preparation preserves runtime bytes. It does not re-encode audio, regenerate artwork, or change loading.

## Attribution and publication

Inventory does not establish redistribution rights. Before public publication, the owner needs to confirm the source and permitted use of music, Garden Squadron models, workshop art, and third-party/generated material. No code or art license has been selected, and this preparation does not label the project open source.

Dependencies remain installed from the pinned lockfile, not vendored into the snapshot. Existing pages reference external font services. This work introduces no new asset/font dependency.
