# Tyrant — app guide

Tyrant is a modding toolkit for Prehistoric Kingdom. The app wraps the `tyrant` command-line tool: everything it does
happens in a workspace folder you choose, never in the game folder (the only exception is the optional data dumper,
which you install and remove explicitly).

## First run

1. Start Tyrant. It opens on **Home** and finds Prehistoric Kingdom through Steam. If it cannot, click
   **Find the game folder…** on Home and pick the folder that contains `Prehistoric Kingdom.exe`.
2. Click **New workspace…** on Home and choose an empty folder outside the game folder (for example `D:\Tyrant\workspace`).
3. Open the **Workspace** tab (its button in the dock at the bottom of Home) and click **Refresh all**. Tyrant
   decompiles the game code into `source/`, indexes the game's assets and, if the dumper is installed, dumps the game
   data. Progress shows in the status line at the bottom; **Cancel** stops the current task.

## Home and tabs

Tyrant opens on **Home**: the game's art, a short intro (hide it with **✕ Hide this**; **i** brings it back) and the
**dock** of tools at the bottom. Click a tool to open it in its own tab. Greyed tools are not built yet.

- **Tabs** keep their place while you look at another tab. **Assets** and **Data** can be open more than once (**+**
  opens another Assets tab); the other tools have one tab each.
- **Ctrl+Tab** / **Ctrl+Shift+Tab** switch tabs, **Ctrl+W** closes one, **Ctrl+L** shows the log, **Ctrl+,** opens
  Preferences.
- The **File** menu opens or creates a workspace, lists recent ones and changes the game folder, from any tab.
- Tyrant reopens your tabs next time (turn this off in **Edit ▸ Preferences**).

## The log

Each tab has a log: what that tab did, its warnings and errors, plus Tyrant's own messages. The **Log** button at the
right of the menu bar (or **Ctrl+L**) shows or hides it; it sits at the side, and **Dock at the bottom** in its header
moves it (drag its edge to resize). A dot on the Log button means the tab has a new warning (yellow) or error (red).
The status line at the bottom shows the tab's latest message; click it to open the log. Errors open the log by
themselves, and an error you can fix shows as a banner in its tab with a button that fixes it. A tab whose log got a
warning or error while you were elsewhere shows ⚠ or ✕ on its title. **Help ▸ Show studio.log** finds the full log file.

## Workspace

The game folder, your workspace and its outputs.


- **Workspace data** shows the asset index, game data and default code. Use **Refresh all** when these are stale.
  Expand **Optional exports and extra code** to see older copies. Re-export or decompile these individually as needed.
- **Tyrant in the game** installs MelonLoader (the community's mod loader, version 0.7.3, checksum-verified) and two
  small Tyrant mods: the data dumper, which does nothing during normal play, and the modding framework, which applies
  the mods you install from the Mods tab. **Run data dump** starts the game through Steam, reads every game database at
  the main menu and closes the game again (about a minute). Tyrant's framework applies no mods during a dump, so it lists
  only the game's own skins and species and the mods you have installed are back the next time you play. Other MelonLoader
  mods in the game's `Mods` folder still load, and could change what's listed. A dump made by an older Tyrant could list
  installed mods as the game's; Check warns about it, and running the dump again fixes it. **Uninstall from game** removes exactly what was installed,
  including installed mods; MelonLoader stays if other mods use it.
  The card shows the framework's version in the game and in this Tyrant ("Framework: 0.1.0 in the game · 0.1.0 in this
  Tyrant") and MelonLoader's version. After a Tyrant update that brings a newer framework, Tyrant offers once to
  **Update Tyrant in game**. **Save framework zip…** saves the framework for players without Tyrant.
  **Write a performance report to the game's log** helps to find out why a modded game is slow (see
  [installing mods](installing-mods.md#the-game-is-slow-with-mods)); it is off unless you tick it.
  CLI: `tyrant game status|install|update|uninstall|performance-report|package-framework`.
  After a game update the first start can take minutes; leave the game open until it closes by itself. If no dump comes,
  the error says why: the game closed, it never started (look at Steam), MelonLoader is gone, or it did
  not load Tyrant's dumper. Until then the status line says what it waits for: Steam, MelonLoader, the game's data or the
  finished dump.
- **Updates:** Tyrant checks GitHub for a new version once a day (**Edit → Preferences → Check for updates when Tyrant
  starts**). A banner offers **Update now** (downloads, checks the signature, installs and restarts; it waits while a job
  runs), **What's new** (the release page) or **Later**. **Help → Check for updates** checks any time. CLI: `tyrant update check`.
- **Copy diagnostics** (also in the **Help** menu) puts versions, the game build and recent log lines (never game files) on the clipboard for
  bug reports.

## Assets

Needs an asset index (Workspace → **Index assets**: the first run takes about two minutes, later runs only read the
files that changed; again after a game update).

- **Browse**: the left column groups bundles the way the game does (one group per animal, plus shared and UI groups);
  ▸ opens a group's bundles. Search matches names, Addressables paths, GUIDs, script names and bundles; **Type**
  narrows to one kind (Texture2D, Mesh, GameObject = prefab, MonoBehaviour = game data, …).
- **Built-in** groups (`Built-in · sharedassets0`, `resources`, `level…`) are the game's own files outside the bundles:
  fences, paths, buildings, scenery and their textures. They browse, preview, export and replace like everything else.
- Click an asset to see its **keys** (Addressables path, GUID and reference, each with a copy button — replacement mods
  point at these), its size, what it **references** (click to follow) and all of its **fields**.
- **Preview**: textures show at once, with **R/G/B/Alpha** views for packed maps. Meshes and prefabs show in 3D after
  **Load 3D preview**, textured like the game (turn **Textures** off for plain shading).
  - Animals are drawn with the game's animal shader rules: cut-out feathers and hair, ambient occlusion and smoothness from
    the extra map, eye colour and pattern colours. Other models use their own textures. The look is close, not exact
    (lighting, rim and fur are approximated).
  - If one part of a model cannot be shown, the others are, with a note.
  - **Skin** switches between the species' diffuse textures. In game, genetics tint them; the preview shows them untinted.
  - **Ground** and **Sky** use the game's own grass, dirt and sand textures and sky cubemaps. The choice is remembered.
  - Navigate as in Blender: middle-drag (or left-drag) orbits, Shift-drag pans, the wheel or Ctrl-drag zooms. Numpad
    1/3/7 view the front, right side and top (Ctrl: the opposite side), 5 toggles orthographic, and . or Home (or
    **Frame**) centres the model. Click the view first so it gets the keys.
  - **Show skeleton** draws the bones of animated models.
  - If the preview says textures need a newer asset index, click **Index assets** on the Workspace tab once.
  - Previews are cached in `<workspace>\cache\previews` per game build and made again after a tool update.
- **Select all** ticks every asset the search and filters match (all pages), **Clear** unticks them, and **Export
  group** exports every asset of the group picked on the left. **Export selected** counts only ticked assets the
  current search shows.
- Tick assets and click **Export selected**: textures become PNG (`assets\textures`), meshes and prefabs .glb
  (`assets\models`), anything else JSON (`assets\json`). A report in `exports\` lists every asset, its keys and any
  failure; one failure never stops the rest. Models are written with their materials; their textures go to a
  `textures` folder next to the `.glb` files, which Blender picks up on import. Animals export with their cutouts (feathers,
  hair) and with ambient occlusion and roughness from the extra map (`<extra>_ORM.png`); their pattern map is exported next
  to them too, but pattern colours need a Blender setup (planned). A bare Mesh is exported without its
  bones; export its prefab (GameObject) to keep them. Very long names are shortened with a short code at the end.
  For plain bones in Blender (no "Icosphere"): in **File → Import → glTF 2.0**, open **Bones & Skin** and tick **Disable Bone
  Shape**, or set **Bone Dir** to **Temperance** (bones then point at their children). The Icosphere is a bone display shape
  Blender's importer adds by default; it is not in Tyrant's files. Save the import settings as an operator preset (the
  preset menu at the top of the import dialog) so Blender remembers them.
  Also tick **Merge Vertices** in the same dialog: a glTF file stores a vertex once per hard edge and UV seam, and without
  merging Blender leaves the mesh cut along every one of them (Seams from Islands, Tris to Quads and UV selection then go
  wrong). Merged, **Seams from Islands** marks just the real UV seams and **Tris to Quads** (Alt+J) rebuilds clean quads.
  Tyrant accepts the merged and quad mesh back as it is.
- **Species**: export one animal's pack — its models, every texture of its group and `targets.json` with each asset's
  key — into `assets\species\<name>`.
- **Sounds** (Species tab; needs a data dump): **Sounds…** on a species lists its sounds by moment (calls, growls,
  footsteps, breathing, eating and drinking, body, combat). A sound marked *shared with N species* plays for all of them.
  **All sounds…** searches every game sound, buttons, buildings and music included (a dump made before Tyrant 0.4 lists
  only the animals' sounds; run the data dump again).

## Mods

- **Make a texture mod:**
  1. Open a texture in the Assets tab, click **Export selected** (or use the exported PNG under `assets\textures`) and edit it.
  2. Click **Replace in a mod…** on that texture (an animal's, or any object's: fences, buildings, scenery): pick a mod (or **New mod…**), leave **Your PNG** empty to use your edited export (or **Browse…**), then **Add to mod**.
- **Replace a model:**
  1. Assets tab → the animal's prefab (GameObject) → **Export selected**, and open the LOD00 `.glb` in Blender (for plain bones see the export notes in the Assets section).
  2. Reshape or replace the mesh; keep the armature, its bone names, the two growth shape keys and the material names. Sculpt or edit with the Basis selected in Shape Keys: the growth keys follow it, so do not repeat the change on them. Do not use Voxel Remesh (it deletes the shape keys). File → Export → glTF 2.0 (.glb).
  3. Assets tab → the prefab → **Replace model in a mod…** → pick a mod (or **New mod…**) → **Browse…** your `.glb` → **Add to mod**. Tyrant checks it, builds its levels of detail and adds it. For one skin only, use the skin's **Model** row in the mod editor.
  4. **The rig edit comes with the model.** If you moved or turned bones in Blender, the model carries that. From the Tyrant panel use **Export model for Tyrant…** (glb or fbx): it writes the model and, beside it, `<file>.glb.rig.json` (or `.fbx.rig.json`) with your whole rig edit, scale included. Keep the two files together. Before anything is added, Add / Replace shows the rig edit the file brings (where it comes from and its bones). If the mod already has a rig edit, pick **Use the model's rig edit** or **Keep the current one**; if the model has none, pick **Keep the current rig edit** or **Remove it**. This is the same in Models → **+ Add**, the model page's **Replace…** and **Re-import**, a skin's **Replace model…**, and Assets → **Replace model in a mod…**. When the model brings a different rig edit, **Use the model's rig edit** is preselected (it replaces the current one); when the model has the game's skeleton, **Keep the current rig edit** is. A model that brings the same rig edit as the mod's asks nothing, and **Re-import** goes straight through when nothing changed: the same rig edit, or a re-export with the game's skeleton over a rig edit, which is kept. A choice whose rig edit breaks a rule (the checks Send runs) cannot be confirmed, but the other one can; when it is the current rig edit, the message says how to clear it. An empty `.rig.json` counts as the game's skeleton.
  5. A plain File → Export (not **Export model for Tyrant…**) cannot carry bone scale. Tyrant then reads the moves and turns from the bones, and warns if that drops a scale the current rig edit had. Moving the armature object itself in Blender counts as a move of the top bone (MainBone).
  6. CLI: `tyrant mod replace-model <mod> <species> <file.glb> [--skin <id>] [--keep-rig | --use-file-rig] [--dry-run]`, `tyrant mod remove-model`, `tyrant mod rebuild-models`. `--dry-run` prints the rig edit the model brings and saves nothing; `--keep-rig` keeps the mod's rig edit whatever the model says; `--use-file-rig` uses the model's skeleton even when it is the game's (which removes the rig edit). With neither, a different rig edit in the model replaces the mod's and a model with the game's skeleton keeps it. Only the errors of the rig edit that would be saved refuse the model. Models whose rig edit moves the top bone (MainBone, or the armature object) were built the wrong way round on many species before Tyrant 0.2.0; Check and Install rebuild them automatically (**Rebuild LODs** does too).
  7. **Your new species' own model.** Models → **+ Add** lists your mod's new species first, as "<name> (this mod)". A rig edit on this species-level model also re-aims the species' head look, which a skin's rig edit cannot do. Skins with their own model keep it but share that head look, so give them the same neck. If your neck edit is only on skins, add one of their model files here: the skins stay as they are and the species gets the head look.
- **Change an animal's size:**
  1. Mod editor → **Sizes +** → pick the species (the game's or your mod's) → **Open**. A mod's own species also has the card under **Size** on its species page.
  2. Four fields, each a number and a slider: **Adult size ×** (0.05 to 5), **Baby size (share of adult)** (above 0, at most 1), **Male size ×** and **Female size ×** (0.1 to 5). The number fields take up to 100; the sliders go to 5, or to the saved value when it is higher. Dragging a slider moves its number field, the size bar, the lengths, the range results and the smallest/biggest line (steps 3 and 4) as you drag; the size is saved once, when you let go, so a drag is one undo step. A number you type is saved when you press Enter or leave the field. The number fields show 3 decimals: a game value such as 0.121014 shows as `0.121`, and is kept whole until you change that field. An unset Adult or Baby field shows the game's value; **↺** puts it back. Male and Female multiply each skin's own sex size, so unset (and **↺**) is 1×; the skin's own sizes show below them, for example `game: 1.08 male / 1.12 female`.
  3. Under them, two rows each have a **Minimum** and a **Maximum** field, as percentages of this species' size: **Nursery size slider range** (the game's own Customize size slider in the Nursery covers this range for this species; random eggs keep the game's range) and **Breeding size range** (the size of this species' bred young). Beside each is what it gives, the adult size × each end at sex 1, for example `→ 1.9× to 13.2× a normal Tyrannosaurus` (a custom species is compared with its template). Until you change them they show the game's values, marked `game's`: in this game Nursery 92.5% to 107.5% and breeding 85% to 115%, the same for every species (a custom species has its template's). Edit either end to set your own, starting from the game's; a set row shows the game's values beside it, for example `game: 85% – 115%`, and **↺** puts the game's back. The ranges take 0.5% up to 2000%, the smallest no larger than the largest; the file keeps them as multipliers (72.5% is 0.725). There is no size limit to set: it is automatic. In game each species may reach the sizes set here, up to Tyrant's 100×, and down to 0.01×. The game's own smallest is 0.05×, and **Adult size ×** takes 0.05 at least, but babies count: a newborn is its share of the adult, so a small adult with a small baby goes under 0.05×. Sizes past 2× show in game, but the game was tuned for normal sizes, so very big animals may clip, get stuck or frame badly. For a wide Nursery slider on a species, set its Nursery range to, for example, 25%–500%.
  4. The size bar shows the original and new sizes, as lengths when the game's model length is known (for example 12.1 m → 10.3 m). Under it, one line gives the real extremes, counting every skin's sexes and the ranges: for example "Smallest hatchling 0.28×, biggest adult 13.2× a normal Tyrannosaurus". Problems Check finds show under the fields: a species that would pass Tyrant's 100× (or go under 0.01×) is an error that says why, for example "The biggest Tyranno Maximus can reach 25.77× a normal Tyrannosaurus (adult 2.63 × female 0.98 × Nursery slider up to 10), more than Tyrant's 100× limit; lower the adult size or the size ranges." (the sex named is the one that gives it, with the skin's own sex size in it); one that can grow past the game's normal 2× gets a warning; and a file from an older Tyrant with its own size limit gets "The size limit is automatic now; this file's limit is ignored and is removed the next time you save." A mod's own species whose record still changes its growth curve or sex sizes (edits made in the field editor before Size existed, which it no longer shows) lists those edits on the card; **Remove old size edits** takes them out, so only Size changes its size. That step cannot be undone.
  5. Changes can be undone. CLI: `tyrant mod size <mod> <species>` (`--adult`, `--baby`, `--male`, `--female`, `--nursery`, `--breeding`, `--clear`, `--remove-record-edits`; each range as `min,max` multipliers, for example `--nursery 0.725,5`). It prints the species' automatic size limit, for example `size limit 0.05 to 13.5 (automatic, from the sizes)`. There is no `--limit`: given one, it says the limit is automatic now.
  6. In Blender (Tyrant panel, N → Tyrant): the **Growth** slider shows the animal's real size from baby to adult, for the sex shown, by scaling the armature object. That scale is only for viewing: **Send to Tyrant** exports the model at the object's own scale. The **Size** box has the same four size fields (the ranges are set in the app; the size limit is automatic); when the model goes to a species (the game's species model or a mod's own species) a change shows at once, and **Send to Tyrant** writes it to the mod. Tyrant takes that as a change made outside the app: it reloads the mod and clears its undo history, so Undo cannot take it back. To go back, set the field again in Blender and send, or use **↺** on the Size card. For a skin the fields are read-only: sizes apply to the whole species, so set them in the app. The size shown is the size you set (up to 100×). Since the size limit follows the sizes, the Size box has a note only when the species (counting every skin and its genetic ranges, as Check does) would pass 100× or go under 0.01×: "In game this is capped at 100×." **Send to Tyrant** raises nothing: it writes the sizes, and the limit follows them. This works for a new mod made by the send too.
- **Replace a sound:**
  1. Species tab → **Sounds…** on the animal (or **All sounds…**) → **Replace…** on the sound.
  2. Pick a mod (or **New mod…**) and **Choose files…**: WAV, OGG, MP3 or FLAC; pick several and one plays at random each time.
  3. From a species' list choose **Only <species>** (the default: other animals that share the sound keep the game's) or **For every animal that uses it**. From All sounds it is for everyone.
  4. **Add to mod**, then **Install to game**. Babies play the new sound higher, as they do the game's.
  5. A whole sound pack at once: mod editor → **Sounds +** → pick the species → **Replace from folder…**. Files named like
     the game's sounds match by name, whatever prefix and take number they have (`AlloAnax_VoxAngry_03.wav` is take 3 of
     **Angry**); each sound gets all its takes (one plays at random). Untick what you don't want, pick the sound for a
     name that fits two, choose **Who hears them** (every animal of the species, or only one of its skins), then **Replace N sounds** (one step that **Undo** takes back). Files that match nothing are
     listed and left out. CLI: `tyrant mod replace-sounds <mod> <folder> --species <id> [--skin <key>] [--dry-run]`.
  6. **Your mod's own species:** mod editor → **Sounds +** lists them under **This mod's species**, by name. A custom species
     plays its template's sounds (an Allosaurus-based species uses Allosaurus' calls), so those are listed, with a line saying
     whose they are. **Replace…** (with **Only <name>**) and **Replace from folder…** write the replacement for that species
     alone (`tyrant.<mod-id>.<species-id>` in mod.json); the template keeps its own sounds. **Who hears them** offers that
     species' own skins. Its species page (**Species database**) has a **Sounds** section under **Size**: each of its
     replacements (and its skins') with its files and volume, **Edit** (the sound's page) and **Remove**, and **+ Add**, which
     opens the same list on this species.
  7. CLI: `tyrant sounds list [--species <id>] [--search <text>]` (a custom species' `<id>` is `tyrant.<mod-id>.<species-id>`: it lists its template's sounds), `tyrant mod replace-sound <mod> <event> <files…> [--species <id> | --skin <key>] [--volume 0-2] [--age-pitch 0-1]`, `tyrant mod set-sound`, `tyrant mod remove-sound`.
- **Lighting (translucency, fur sheen):** a skin's, species' or vanilla skin's **Material** page starts with a **Lighting** card: **Start from** (Same as species for a skin, the game's own, None, a game preset, or Like species), then six values (Translucency, Translucency colour, View dependency, Fur sheen, Sheen intensity, Sheen sharpness). A value you don't set shows the start's, marked "(start)". The slot line counts the game's 15 lighting slots (this mod, the game, other installed mods) and turns yellow past 15. **Clear lighting** removes it. Undo works. With a dump from before the December 2026 update the card says to run a new data dump; you can still set values. Details: [mod format, Lighting](mod-format.md#lighting-translucency-and-fur-sheen). CLI: `tyrant mod lighting`.
- **Edit a mod:** **Open** a mod in the Mods tab (a new mod opens by itself) to edit it in its own tab.
  - The list on the left has **Mod details**, each **skin**, each **texture replacement**, models, sounds and **Check**; the page on the right edits what you picked.
  - **Texture replacements → + Add:** pick a species to list its skins' textures (adult and baby colour, normal, extra, pattern, fur maps; ones other species use too are marked), or search any game texture; **Replace…** picks your PNG. CLI: `tyrant species textures <species>`, then `tyrant mod replace <mod> <texture> <png>`.
  - Every change is saved at once. **Ctrl+Z** / **Ctrl+Y** (or **Edit ▸ Undo / Redo**) step back and forward. Replacing or deleting a file cannot be undone.
  - **A skin:** rename it (its id stays, so saved animals keep it), pick a swatch, and for each sex replace a texture with your PNG (**Replace…**) or go back to the base skin's (**Use base**).
  - **Colours** sets the pattern colours of normal animals and the colours of albino, melanistic and leucistic ones, with a 2D preview of six random animals (approximate: no lighting). Pick one colour or a gradient, and a range or a **Fixed** value; **From base skin** leaves a field to the base skin, and **Exact colours** turns off the random tint.
  - **Material** (on a skin's page) sets how the animal's material looks, for the animal's own material (named at the top, for example *Material: Titanoboa*):
    - **Iridescence** (tick to turn it on; unticked keeps the game's settings). It starts ticked when the skin's base skin
      shimmers in the game (Microraptor's: its strength reads *game's, 25 %*), and unticking it then saves strength 0. On a
      species page it starts unticked with *Game's (only some skins shimmer)*, since only some of a species' skins do:
      - **Strength**, and under **Per mutation** **Albino / Melanistic / Leucistic** (✕ = same as normal). Strength 0 turns the sheen off, even on species that have it in the game.
      - **Baby strength** (`babyStrength`): a hatchling's shimmer, sliding to **Strength** as the animal grows up. It reads *game's, none* until set (the game's babies never shimmer); ✕ hands it back to the level below. Baby strength 0.3 with Strength 0 gives a shimmer only the young wear. A look that shimmers only as a baby counts as ticked, and unticking over a level below that has a baby shimmer saves both strengths 0. The preview shows the adult.
      - **Varies between animals**: 15 % by default; each animal's spread is stable and nothing is saved.
      - **Colours**: **Game's**, **Import image** (a ramp PNG), **Gradient** (up to 32 stops) or **Real iridescence (thin film)** with a **Film thickness** slider (starts at 420 nm).
      - **Where**: **Everywhere**, **Game's**, **Import image** or **From a map channel** (extra, pattern or fur, and a channel; **Invert**; **Edit a copy** when the skin only has its base skin's map).
      - **Game's** under **Colours** and **Where**, over a ramp or mask a level below sets (species, starting skin), saves `"game"`: the game's own wins; with nothing below it only clears this level's choice.
      - **Species** under **Colours** and **Where** takes that vanilla species' ramp or mask (pick it in the list beside): saved as `{ "species": "<id>" }`, a reference; the game's image is never copied into the mod (the preview reads it from your game files).
      - **Start from a species…** (above **Strength**; it lists the species whose skins shimmer, from the data dump) fills this level from that species: its ramp and mask (by reference), its shaping and strength, and turns iridescence on. The rest stays, everything can be edited after, and **Ctrl+Z** takes it back. It needs the data dump and the asset index.
      - **Edge falloff**, **Falloff curve**, **Brightness offset**.
    - **Fur** has two mask rows, **Fur mask** and **Baby fur mask** (**Import image** with a PNG; ✕ goes back to the one below; **Game's**, shown when a level below sets a mask, saves `"game"` so the game's own wins; a baby mask left out uses the adult one; one file serves both sexes), and the settings **Fur length**, **Fur droop** (0–2) and **Droop direction** (x, y, z, each −1 to 1). **Start from a species…** (species with fur) turns **Grow fur** on and copies that species' fur length, droop, wind and droop direction; the fur masks stay. **Grow fur on skins without fur** turns the game's fur on for species that have none (it also sets a fur length of 0.15 when nothing gives one, and unticking takes that length back while it is unchanged). When a level below (the species, a starting skin) grows fur, the box shows ticked with a note, and unticking it saves `"grow": false` for this level. **Fur on** (**Babies**, **Adults**, **Both**, **Game's**) is `fur.age`: which ages wear fur. Tyrant grows it on an age the game gives no fur map (Acrocanthosaurus' adults), and gives the age without fur an all-black fur mask, the way the game removes baby fluff; the age sets the fur length to 0.15 when nothing gives one, as **Grow fur** does; **Game's** removes the key (the skin's fur maps decide) and takes that length back unless **Grow fur** is ticked. With an age chosen, **Grow fur** adds nothing. A level below's age shows chosen with *Chosen by a level below*, and **Game's** is then greyed out (pick the age you want instead). Grown fur needs tessellated fur in the game's graphics settings, and the preview here shows no fur, so tune the look in game (the in-game editor's Fur tab has the same **Grow fur** switch).
    - The settings below it (**Surface**, **Detail**, **Eyes**, **Fur**, **Cutout**; **Rim / fresnel** only where a mod still sets it, because the December 2026 game update removed those settings) show what the skin, its base skin, the species or the game gives; type a number or pick a colour to override one, **✕** goes back to the value below. The order is skin, base skin, species, game.
    - The 3D view above previews it live. It approximates the game: the shimmer follows the viewing angle only, and a **Smoothness** override is shown as a multiplier on the extra map's smoothness. Check the real look in the game.
    - Material files are in the undo history: **Ctrl+Z** also takes back a material change (the files in `materials/`).
    - CLI: `tyrant mod materials <mod> <skin> --show | --set file.json | --clear | --ramp png | --mask png | --fur-mask png | --fur-infant-mask png | --preset <species> --kind iridescence|fur` (`--preset` starts the material from a vanilla species, as **Start from a species…** does; `--species <id>` for a species; `--species <id> --vanilla-skin <name>` for a vanilla skin; `--material <name>` picks the material).
  - **Species materials** (side list, **+ Add**): pick a species; its page is the same **Material** card, worn by every skin of the species under the skin's own settings. **Remove** deletes them. When two mods set the same species, the later one in the load order wins, and the Mods tab lists the clash (it is logged in the game too).
  - **Vanilla skin materials** (side list, **+ Add**): pick a species, then one of the game's skins. Its page is the same **Material** card; it restyles that game skin in place, for every animal wearing it. Mod skins based on that vanilla skin are not affected. **Remove** deletes them. A **From a map channel** mask on a vanilla skin uses the game's own texture at runtime. Files go to `materials/vanilla-skins/`, see `docs/mod-format.md`.
  - **A skin's files** list only the slots the species' shader uses (for example no fur for Stegosaurus, no pattern for
    Carcharodontosaurus), plus any the skin already has.
  - **Colours** also shows one animal in 3D above the six 2D animals: **Male / Female / Infant** switch its textures, **↻**
    shows another animal (the same one as the first 2D animal). It needs a data dump and an asset index (Workspace tab).
  - **Default texture compression** (mod details): Match the game or BC7 for all the mod's textures, with the estimated memory in game. Each texture slot and replacement has its own choice (Mod default / Match the game / BC7) and shows the format and size it gets. CLI: `tyrant mod set-compression <mod> auto|bc7|default [--texture <file>]`.
  - **Models the mod no longer uses** (mod details): before 0.2.2 Tyrant kept every version of a model you replaced, and these went along to the game's folder. When a mod has any, the page says how many and how large they are; **Move them to the Recycle Bin** cleans them up. Install the mod again to take them out of the game's folder too. Your own files in `models\` and ones you edited there stay. CLI: `tyrant mod remove-unused-models <mod> [--dry-run]`.
  - **Remove skin…** asks first and can delete its files; its number in the game stays reserved.
  - **Models** lists the species whose model the mod replaces; **+ Add** adds one here (pick the species, **Browse…** your `.glb`, **Add**). A model's page shows it in 3D with **LOD 0 / 1 / 2** (as the game draws it near and far), its vertices against the game's, its problems, and **Replace…**, **Rebuild LODs** and **Remove**. Above the preview a **Skin** picker shows the model wearing one of the mod's skins (the skins of that species that use this model; a skin's own model page offers that skin): the model with the skin's own maps, as the game draws it, where maps a skin does not have come from the skin it is based on. It opens on the species' starting skin, else the first skin, and remembers the choice while the app is open. **Game's materials** shows the model with the template's own textures, before any skin's maps, so its colours differ from the skin's. The LOD buttons switch both views; a model with problems (no built levels of detail) says why instead of showing the game's. When you export your `.glb` again after adding it, the page says so and offers **Re-import**. A skin's **Model** row shows whether it wears its own model, the species replacement or the game's, with **Replace model…** and **Use species model**.
  - **Sounds** lists the mod's sound replacements with who hears them; **+ Add** picks a species (or **All sounds**) and **Replace…** on a sound adds it to this mod. A sound's page sets who hears it (**Only one species**, **Only one skin** or **Everyone**, then **Apply**), its files (**Add files…**, ✕ to drop one), **Volume** (0–2) and **Baby pitch** (how much higher young animals sound; 0 = like adults), **How often** (**Like the game**: your sound plays when the game's own does, keeping its silent turns; **My own chance**: a 0–100% slider), and **Remove**. CLI: `tyrant mod set-sound <mod> <event> --chance 0.3` or `--like-game`.
  - The **Mod** menu has Install, Check, Restore cutouts, Open folder and Remove from game.
  - If the mod's `mod.json` is changed elsewhere (another program, `tyrant mod …`), the tab reloads it when you come back.
- **Mods tab:**
  - **Check** lists problems: errors stop an install, warnings don't.
  - **Install to game** copies the mod into the game. The first time, it also installs MelonLoader and Tyrant's framework, after asking.
  - **On** switches a mod for the next game start. **Remove from game** takes it out again.
  - **Several mods at once:** tick mods in the first column (the box at the top ticks all), then **Install to game** or **Remove from game** above the list. Tyrant asks once for all of them. Installing skips mods that are up to date (unless all the ticked ones are) and mods only in the game, and turns on mods that were off. Removing a mod that is only in the game deletes the only copy; the question names each one. A removed mod goes last in the load order when you install it again. A mod with problems is skipped and the rest go on; mods that failed, or that were not reached because you cancelled or started the game, stay ticked. CLI: `tyrant mod install <id> <id>…` or `--all`; `tyrant mod remove <id> <id>…` or `--all` (keeps mods only in the game unless you add `--include-game-only`).
  - A mod installed before Tyrant cooked textures says **Reinstall to cook textures** (a game-only mod says *textures not cooked*); install it again to cook it.
  - *Changed since install* means you edited the workspace copy; install again to update the game.
  - When Tyrant's files in the game (the framework or the data dumper) are missing or not the ones this Tyrant brings, the Mods and Workspace tabs say so with an **Update Tyrant in game** button.
  - **Add mod from zip…** adds a shared mod to the workspace (it asks before replacing a mod with the same id).
  - **Bring in looks:** the game's in-game editor saves iridescence and fur changes into the installed copy of a mod (a mod made in the game, **Vanilla Looks**, is a mod that exists only there). **Install**, **Remove from game**, **Delete** (with removal from the game) and **Uninstall from game** would throw those away, so they first ask **Bring in looks made in the game?**. Each mod is listed with its changed material folders, each ticked **Bring in** (untick one to let it go). Where the game's copy and the project's both changed, choose **Game's** (the default) or **Project's**. A mod that exists only in the game gets **Copy to workspace first**. `UserData/Tyrant/Looks` (the looks of single animals, one file per save: `Looks/<save>.json`) and `UserData/Tyrant/Masks` (the images they may use) are not touched by any of this, not even by Uninstall. CLI: `tyrant mod looks <mod> [--bring-in] [--folder <folder>]` lists or brings them in; `install`, `remove`, `delete --yes`, `dump uninstall` and `game uninstall` stop with `GAME_LOOKS_PENDING` unless you add `--bring-in-looks` or `--discard-game-looks`.
- **Share a mod:** in the mod editor, **Mod → Export for sharing…** saves a zip players unzip into the game folder; its
  README says what it needs. CLI: `tyrant mod export <id>`, `tyrant mod import <zip>`.
- **Add a skin:**
  1. On the Species tab, click **Add a skin…** for a species.
  2. Fill in the form:
     - pick a mod (or **New mod…**) and name the skin;
     - choose the vanilla skin to start from and which sexes;
     - optionally tick **Also normal, extra, pattern and fur maps** (the babies' maps come along; the baby colour map always does).
  3. Tyrant copies that skin's textures into `mods\<id>\skins\<skin>\`. Edit them, then **Check** and **Install to game**.
  4. In the game's Nursery the new skin appears next to the vanilla ones, and the row scrolls when there are many.
  - This needs a data dump (Workspace → **Run data dump**).
- **Clean up skin numbers…** lists skins whose mods are gone; forget the ones you won't reinstall.
- **Restore cutouts** appears under a Check result when a colour PNG lost the see-through feathers or hair of its vanilla texture (an editor saved it without alpha). It copies the vanilla transparency back; install again afterwards.
- **In the game's Nursery,** a grid button next to **Design** (on every species with a skin to pick) opens **All skins**: every skin with a search box (skin or mod name). Click a skin to wear it; close with the X or Esc.
- **The in-game editor** has a small **T** button in two places. Click a placed animal: the button at the bottom of its info panel, beside **Sell** (and **Move**), opens the editor on that animal, on **This animal**. In the Nursery, the button right of the animation list (**Fidget**) opens it on the preview animal, on **Whole skin**, and the window follows the Nursery's skin, sex and species. In the Nursery, **This animal** is **Next created**: **Save** arms the look for the next animal you incubate from the preview (same species, skin and sex); **Incubate** binds it to that animal (kept with the save while it incubates or waits), and it becomes the animal's own look when you place it. It needs a park that was saved once. See [the in-game editor](mod-format.md#the-in-game-editor).
- **Update Tyrant in game** (Workspace tab) appears after a Tyrant update; installing a mod also updates the framework.
- **Start the game.** `MelonLoader\Latest.log` lists the mods Tyrant loaded, each texture it replaced and each sound the first time it plays.
- **The file format** is described in `docs/mod-format.md`.

## Data

- **Tables**: every dumped type as a table (species are `AnimalData`). Click a column header to sort, type in the
  filter box to narrow rows (every word must match somewhere), choose columns with **Columns**, tick rows and click
  **Compare** to see them side by side, and export the whole type with **Export CSV** / **Export JSON**.
- **Browse**: pick a type and an object to see all of its fields as a tree; references to other assets show as
  `→ name (type)`.
- **Localization**: every in-game text in every language; tick the languages to show and search terms or text.

## When something goes wrong

- Errors appear in a red banner in the tab that caused them, with a button that fixes the usual cause (pick the game
  folder, pick a workspace, install the dumper, refresh outputs). Other errors and warnings go to the tab's log, which
  opens by itself when an error arrives.
- If the background core stops, Tyrant restarts it (up to three times a minute) and reopens your workspace.
- Logs: `<workspace>\logs\studio.log` (what Tyrant did in that workspace) and
  `%LOCALAPPDATA%\com.tyrant.toolkit\logs\core.log` (the core's own log). The dumper's log is
  `<game folder>\MelonLoader\Latest.log`.

## Custom species: the starting skin

A new species' form has a **Starting skin** section: **Copy a skin** (any base-game species and skin; another
species' textures need that species' model) or **My own PNGs** (male diffuse, optional female). The skin it makes
is listed in the side list with a *Starting skin* tag and opens a normal skin page (PNGs, colours, model, sounds,
portraits with **Render from 3D…**). The species page's Skins section then shows **Starting skin: <name>** with
**Open**, and **Template skin**: the template's skin the game copies to make it, which also supplies any map without a PNG of its own.
Species without one show the older controls and **Make an editable starting skin**.
If the page and Check say the template has no such skin number, the game would skip the species for every player ("species skipped: starting skin 21 is not in the template"). Pick a skin the template has, then export again.
**Make default** beside another skin in that list makes it the starting skin; the old one stays as an ordinary skin, and the two swap places in the picker order.

The same Skins list sets the order of the species' skins in the Nursery skin picker: drag a skin, or use its **↑** / **↓** buttons or Alt+↑ / Alt+↓. The hint "Drag skins to set their order in the Nursery skin picker." sits above it. Before an order is saved the list shows the game's current picker order, afterwards the mod's. For a species without an editable starting skin the hint reads "Setting the skin picker order needs an editable starting skin." (use **Make an editable starting skin**). The order is display only and never changes skin numbers or saved animals. CLI: `tyrant mod skin-order <MOD> <SPECIES-ID>` and `tyrant mod set-skin-order <MOD> <SPECIES-ID> <SKIN>...`.

**Social**, under the species form's stats, sets how the species lives with others: group size (fewest and most males
and females, whole numbers), space per animal, range overlap, how closely adults stay and act together, its leader, how
long adults can be alone and how often they call to the group. Each shows the template's value; **Save species** saves them. If it says
the data dump has no group sizes, run the data dump again from the Workspace tab.

**Nursery picture**, under the species page's Prefab and look, sets the picture on the species' Nursery card and in
the Nursery's species panel (a PNG; the game's are 512×256). It is not the Paleopedia page's picture.
**Paleopedia picture**, below it, sets the big picture on the species' own Paleopedia page (also its row in the
Paleopedia's animal list and its notifications; a 16:9 PNG, the game's are 2048×1152). Each has **Choose PNG…** and
**Use template picture**, which goes back to the template's. **Save template picture…** saves the template's own picture
as a PNG wherever you choose, to design yours over (Nursery pictures have a transparent background; Paleopedia pictures
are full 16:9 scenes); it needs the data dump and the asset index. These are the game's pictures, for your reference
only: don't share them or put them in the mod (Tyrant will not save them into the mods folder). The CLI's
`tyrant species save-picture` does the same.

**Paleopedia text**, in the species form, is what its Paleopedia page says: the description, character notes and social
info. Pick a language, type, and press **Save species**. Write English first: every other language uses the English text
until it has its own (its fields show the English greyed out, marked **Uses English**); typing translates a field and
**Use English** empties it again. Other languages also take a translated name; the English name is the **Display name**.
Empty English character notes or social info show the template's. **Text files** below it lists where each text is stored.

**Delete species…** at the bottom of the species page removes the species with its skins, models, sounds and
prefab settings, after a dialog that lists them and any other workspace mods that use the species. Its files go to
the Recycle Bin unless you untick that. Saved parks with the species can no longer load its animals.
