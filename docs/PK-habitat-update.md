# Updating custom species for the December PK habitat changes

Back up the mod folder, including animals.db. Refresh the workspace game data dump using the updated game. A pre-update dump lacks the new habitat fields.

1. Save pending edits. On the Mods tab choose **Update outdated databases** to preview all workspace species with legacy habitat settings. Confirm to save a backup under `backups/species` and update each affected mod. Reopen species editors to see changes. For a single species use **Update database** on its species page instead.
2. Review **Habitat**. Choose biomes, minimum water area and the four temperature limits. The old water affinity and water fractions cannot determine an area. Enter whole degrees in increasing order from minimum tolerance through the comfort range to maximum tolerance.
3. In the full animal record, review **habitatPreferences / natureCover** for forest, shrub, plains, barren and aquascape. Check the rest of the record, especially indexed arrays whose order may have changed.
4. Save the species, run Check, reinstall and test spawning in a sandbox before republishing. Verify materials, rigs, growth and save/reload.

Updating carries over edited values with matching editable paths and field kinds. Unchanged values follow the new template. Unmatched edits and obsolete temperature, foliage and water stats are dropped. There is no automatic conversion of habitat values. Restore the backup if you need to recover old settings.

## Model files

Keep your source exports. Model import and removal clear Studio Undo history. Successful replacement or removal retires the previous unshared, unmodified Tyrant import, its reported LOD meshes and its build report. Older orphaned files are not scanned. Updating a regular texture, skin slot or material image overwrites the slot's PNG in place.
