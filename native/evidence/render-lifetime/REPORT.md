# Native render resource and whale-material checkpoint — 2026-12-12

Development branch `dev/native-render-lifetime-20261212`, based on docking checkpoint `8ebc867`. No main merge, deployment, production access, or player-data change.

## Implemented

- Preserve original whale `0x122033` emissive parameter in the source-lit material and shader, adding emission before fog. Other source-lit materials default to zero emission.
- Release only per-view directly-generated derelict meshes. Cached ship/model clone templates are not owned or destroyed by this component.
- Release the view-owned sky material and restore/rewire the prior sky correctly even if an older view is torn down before a newer one. Existing sunlight parenting remains intact.

## Actual validation

Unity **6000.0.62f1**, Linux Editor, actual Unity objects (not stubs):

```sh
unity-editor -batchmode -nographics -quit \
  -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.RenderLifetimeChecks.Run \
  -logFile /tmp/qub3-render-lifetime.log
```

Final serialized run exited **0**, result [editor-result.json](editor-result.json) `passed:true`. Four actual world rebuild/clear cycles each measured **30 baseline meshes →32 active →30 cleared**. Mesh references were destroyed, two shared cached-ship clones survived, and nested sky materials were released/restored. Material count returned from 35 with the view-owned sky to 34 after teardown. The actual imported whale model had exactly one source-lit emissive material with RGB `[18,32,51]/255`; the material declares the shader property and source contributes emission before fog.

The final test also restores its temporary active QualitySettings values; `qualitySettingsRestored:true`, with no tracked settings drift.

The first test invocation failed compilation because `Shader.HasProperty` is not a public API; fixed the test to use real `Material.HasProperty`. That failure is retained in local support output, not erased. A fresh-project licensing startup delay resolved without changing licensing configuration or shared processes.

## Not yet validated

No graphical player render comparison, GPU screenshot acceptance, player-deferred-destruction soak, or performance claim follows from these Edit-mode checks. The shader source/material are verified; visual appearance still needs the lead's actual player build/review. Windows/console acceptance and full-game parity remain incomplete.

## Integration

Cherry-pick this branch's source checkpoint onto the lead's development branch. Review `WorldView.cs` context against any intervening changes, preserve station code and shared-template ownership. Run the executable Editor check above, existing `VisualChecks.Run`, then the ordinary native player/build checks. This is not a release authorization.
