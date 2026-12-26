# Tyrant app — manual smoke test

Run before each release, on a machine with Prehistoric Kingdom installed through Steam. Steps marked **(game)**
change the game folder or start the game.

Development build: `dotnet build Tyrant.slnx`, then in `studio/`: `npm run tauri dev`.
Release build: `npm run build:app`, install `studio/src-tauri/target/release/bundle/nsis/Tyrant_0.1.0_x64-setup.exe`.

1. The window opens on Home: the two-sauropod art, the intro card and the dock. Open **Workspace** from the dock: it
   shows the detected game folder, its build and Steam app 666150.
2. **New workspace…** in an empty folder: the workspace path and an empty Outputs table appear.
   **Show in Explorer** opens it. Closing and reopening the app reopens the same workspace.
3. Pick a folder inside the game folder as a new workspace: a red error explains why and offers **Pick workspace folder**.
4. **Decompile code**: the status line shows progress and the Workspace tab's log (Ctrl+L) lists each step; Outputs lists six `Code:` rows marked current.
5. **Index assets**: completes with an asset count in the tab's log.
6. **(game)** **Install dumper**: the status becomes *Installed*.
7. **(game)** **Run data dump**: confirm the prompt; the game starts and closes by itself; the log reports
   objects, types and languages; Outputs shows *Game data*.
8. Data → Tables: AnimalData opens first; sort by a numeric column (numbers sort by value); filter `herbivore`;
   choose columns; tick two species and **Compare**; **Only differences** toggles.
9. **Export CSV**, open it in Excel: accented names (e.g. French text) display correctly.
10. Data → Browse: pick a type and an object; nested fields expand; **Copy JSON** works.
11. Data → Localization: English shows; ticking another language adds a column; searching finds a term.
12. End `tyrant.exe` in Task Manager: a red bar says the core restarted; the workspace is open again and
    the Workspace tab still shows its status.
13. Start **Run data dump** and close the app while the game is starting: `tyrant.exe` exits within a few seconds
    and `<game>\UserData\tyrant.dumper.request.json` does not exist.
14. Assets: with the asset index built, the Assets tab lists groups and assets; searching `carcharo` finds the
   Carcharodontosaurus textures and prefab.
15. Click a skin texture (`..._D`): the PNG preview appears; R/G/B/Alpha change the view; **Copy Addressables path**
   puts the path on the clipboard.
16. Click the Carcharodontosaurus prefab and **Load 3D preview**: the animal appears, can be orbited, and
   **Show skeleton** draws its bones.
17. Tick two textures and the prefab, **Export selected**: the notice reports 3 exported and the report path;
   `assets\textures` holds the PNGs and `assets\models\<prefab>` the .glb files.
18. Species → find Carcharodontosaurus → **Export pack** → **Show in Explorer** opens `assets\species\carcharodontosaurus`
   with `models\`, the textures and `targets.json`.
19. Assets → filter `Acrocanthosaurus`, select the prefab (GameObject), **Load 3D preview**. The animal is textured
    (not dark/metallic), stands on grass with a shadow under its feet, and a blue sky with the horizon below is behind it.
    If the preview asks for a newer asset index, click **Index assets** on the Workspace tab and load it again.
20. Middle-drag orbits, Shift+middle-drag pans, the wheel zooms without scrolling the panel. Click the view, then press
    numpad 1: the head faces you. Numpad 3: the animal's right side. Numpad 7: from above, head towards the bottom.
    Numpad 5: orthographic. Numpad . (or Home): the animal is centred again.
21. **Skin** lists the species' `_D` textures with the worn one selected; choosing another changes the body, choosing
    the first again puts it back. Untick **Textures**: plain shading; tick it: textures return.
22. **Ground** → Desert, **Sky** → Evening: both change. Close and reopen the app, preview a prefab: Desert and
    Evening are still chosen. Set them to None: the plain dark-green background, no floor.
23. Tick the prefab, **Export selected**, open the `.glb` in Blender 5.2 (File → Import → glTF): the model is textured,
    and `assets/models/<name>/textures/` holds the PNGs.
24. Assets → open `T_carcharodontosaurus_alt1_male_D` → **Replace in a mod…** → New mod `red-spot-carcharo` → leave Your PNG empty
    (after exporting and editing it) → **Add to mod**: the notice says to install it from the Mods tab.
25. Mods: the mod shows *Not installed* with 1 texture; **Check** says no problems (or warns about size if it differs).
26. **(game)** **Install to game** → confirm: the notice says it was installed; the row shows *Installed* and **On** is ticked;
    `<game>\UserData\Tyrant\Mods\red-spot-carcharo\` exists and `<game>\Mods\Tyrant.Framework.dll` is present.
27. **(game)** Start the game, spawn a male Carcharodontosaurus with the alt1 skin: the red spots show. `MelonLoader\Latest.log` has
    `red-spot-carcharo 1.0.0: 1 texture replacement(s)` and `replaced T_carcharodontosaurus_alt1_male_D (_AdultDiffuse) on …`.
28. **(game)** Close the game, untick **On**, start again: vanilla skin. **Remove from game**: the folder is gone.
29. **(game)** Workspace → **Run data dump** (once). Species → Carcharodontosaurus → **Add a skin…** → name `Red spot`, base `Alt 1`, Male only,
    mod `red-spot-carcharo` → **Add skin**: `mods\red-spot-carcharo\skins\red-spot\male_D.png` exists. Paint on it.
30. Mods → **Check** (no errors) → **Install to game**.
31. **(game)** Start the game → Nursery → Carcharodontosaurus → male: a new swatch "Red spot" is next to the vanilla ones; choosing it shows
    your texture; vanilla skins are unchanged. `MelonLoader\Latest.log` has `Carcharodontosaurus: 1 skin(s) added.` and
    `skin red-spot-carcharo/red-spot (male) on …`. The swatch sits right after the vanilla ones (no gap where the 12 hidden
    reserved positions are), and no "(skin from a removed mod)" swatch shows.
32. **(game)** Place the animal, save, quit, load: it still wears Red spot.
33. **(game)** Close the game, **Remove from game** (now no installed mod adds skins), start and load: the park loads; the animal
    shows the first vanilla skin; the log still has `Carcharodontosaurus: 0 skin(s) added, 1 kept as stand-ins for removed mods`.
    Save, then reinstall: Red spot is back (the stand-in kept its number).
34. **(game)** With 6+ skins for one species (add more skins), the Nursery skin row scrolls sideways.
35. Mods → **Clean up skin numbers…** after removing a skin mod: it is listed; **Forget selected** (confirm) clears it.
36. Edit `mods\blue-green-stripes\mod.json` by hand (no editor before the GUI overhaul): add to the skin
    `"colors": { "tint": { "hue": 0, "saturation": 0, "value": 0 } }`, then **Check** and **Install to game**.
37. **(game)** Nursery → Carcharodontosaurus → Blue-green stripes: generate several animals; the stripes keep their exact colours (no dull ones).
38. In `mods\test-skins\mod.json`, give Purple spots `"colors": { "pattern": { "a": "#ffe000", "b": "#ff6000", "strength": 0.8 } }`;
     Check, Install. **(game)** Normal animals of Purple spots show yellow to orange pattern colours where the pattern map is red.
39. **(game)** Place one, save, quit, load: same colours. `Latest.log` has `Skin pattern colours were kept for a loaded or bred animal.`
40. **(game)** Close the game, remove `test-skins`, start and load: the park loads; that animal looks like the first vanilla skin.
41. Workspace → **Index assets** twice: the second run is much faster (only changed files are read). Assets lists
    `Built-in · sharedassets…` groups; a fence texture (search `fence`) previews and exports to a PNG.
42. Assets → **Select all** with a search typed: **Export selected (N)** matches the result count; **Clear** sets it to 0.
    Pick a group, **Export group**: the notice reports the group's asset count.
43. **(game)** Fence texture → **Replace in a mod…** → new mod with a recoloured PNG → **Install to game**. Start the game,
    place that fence: the new texture shows on the fence and in the build menu. `MelonLoader\Latest.log` has
    `Replaced … on game materials`.
44. **Copy diagnostics** and paste: versions, build, workspace and log tails appear.
45. **(game)** **Uninstall from game**: the notice says the game folder is back to vanilla; `version.dll`,
    `MelonLoader\`, `Mods\`, `UserData\` and `UserLibs\` are gone from the game folder (if Tyrant installed them).
46. Release build only: the installed app starts, finds the core next to itself (step 1 works) and installs the
    dumper from its own `sidecar\dumper` folder.
47. Assets → Acrocanthosaurus prefab → **Load 3D preview**: feather/hair edges are cut out (no solid sheets), the body is
    not shiny metal, the eyes look wet. A fence prefab shows its own texture.
48. Mods → open a skin mod on Stegosaurus → the skin's files show no **fur** row; on Carcharodontosaurus no **pattern** row.
49. Colours → set Colour A red, Colour B blue: the 3D animal and the first 2D animal show the same colours; **↻** changes
    both; **Infant** shows the infant textures; switching to another tab and back keeps the view (it paused while hidden).
50. In a test workspace without `data\`, open the mod editor's Colours: the 3D area says to Run data dump; the 2D strip
    still draws.
51. Assets → Carcharodontosaurus prefab → **Export selected** → open the LOD00 .glb in Blender 5.2 (plain bones) → sculpt the head bigger in
    Sculpt Mode with the Basis selected in Shape Keys (the growth keys follow; do not sculpt them) → File → Export → glTF 2.0 (.glb).
52. Assets → the prefab → **Replace model in a mod…** → new mod `big-head-carch` → Browse… your .glb → **Add to mod**: the notice names
    3 LODs. Mods → open it: Models → Carcharodontosaurus shows the big head; LOD 1 and LOD 2 show simpler versions; the numbers sit near
    the game's.
53. **(game)** Install, start the game, place a baby Carcharodontosaurus: big head; it grows into an adult with the big head; it walks
    normally (feet on the ground) and wears its skin. `MelonLoader\Latest.log` has "Replaced Carcharodontosaurus's model".
54. Give a skin its own model (skin page → Model → Replace model…): in the Nursery that skin shows its model, other skins the species
    model; switching an animal back to another skin puts that skin's model (or the game's) back.
55. Export the .glb from step 51 again from Blender: the model's page says it changed since you added it; **Re-import** brings in the
    new version (Ctrl+Z goes back).
56. Workspace → Tyrant in the game shows "Framework: 0.1.0 in the game · 0.1.0 in this Tyrant" and MelonLoader's version.
57. Mod editor → Mod → **Export for sharing…** on a skin mod: the zip holds `UserData\Tyrant\Mods\<id>\…` and `README.txt`;
    older model builds are not inside.
58. In a second workspace: Mods → **Add mod from zip…** → the mod appears; doing it again asks to replace it.
59. Workspace → **Save framework zip…**: the zip holds `Mods\Tyrant.Framework.dll`, `UserLibs\…` and `README.txt`.
60. **(game)** With Tyrant uninstalled from the game, install MelonLoader by hand, unzip the framework zip and the mod zip
    into the game folder and start the game: the mod shows (MelonLoader's log lists it).
61. A build without `studio/src-tauri/updater-key.pub` content: Help → Check for updates says updates aren't set up in this
    build; Tyrant keeps working.
62. Edit → Preferences → untick **Check for updates when Tyrant starts**, restart: no update check runs.
63. **(after the first signed release)** An older installed Tyrant shows "Tyrant X is available"; **Update now** installs it
    and Tyrant restarts on the new version; the framework offer follows when its framework changed.
64. **(game)** Workspace → **Run data dump** once more: `<workspace>\data\audio\events.json` appears; Species tab →
    **All sounds…** finds "click" and music without the "only the animals' sounds" note.
65. **(game)** Species → Carcharodontosaurus → **Sounds…** → Calls → **Replace…** on the social call (*shared with N species*),
    pick two short OGGs, keep **Only Carcharodontosaurus**, add to a mod and install. In the game, a Carcharodontosaurus calls
    with your files (one at random) while an Acrocanthosaurus beside it keeps the game's call, also when both call together.
    `MelonLoader\Latest.log` has "Replaced event:/… for Carcharodontosaurus".
66. **(game)** All sounds → a button click → **Replace…** (for everyone) → install: every click in the game's menus plays your
    file.
67. **(game)** Lower the game's Sounds slider: the replaced calls and clicks get quieter with it, down to silent at 0.
68. **(game)** A baby Carcharodontosaurus calls higher than an adult; set **Baby pitch** to 0 on the sound's page, install: the
    baby sounds like the adult.
69. **(game)** Replace the large-theropod breathing (Breathing group, a looping sound): it loops while the animal breathes and
    stops when it stops (or when the animal is removed).
70. **(game)** Delete one of the mod's sound files from `<game>\UserData\Tyrant\Mods\<id>\sounds\`, start the game: that sound
    plays the game's original and `Latest.log` says which file could not be opened; Tyrant's Check on the workspace copy is
    still clean (the workspace file is there).
71. **(game)** The Allosaurus Anax mod with no chance set (Like the game): its replaced growls come about a third less often
    than if every growl the game starts played a file, and a far-away Anax stays quiet.
72. **(game)** The growl's page → **My own chance** at 20%: the Anax growls noticeably less; at 100% every growl the game
    starts plays one of your files.
73. **(game)** A chance on a looping sound (a breathing replacement): it still loops while the animal breathes, and Check warns
    that a chance is only for one-off sounds.

**Blender (Blender 5.2 from Steam; Tyrant's add-on):**

74. Workspace → **Blender** card shows *Blender 5.2.2* and its path; **Install add-on** → "Add-on 0.1.0 installed". Restart
    Blender: Edit → Preferences → Add-ons lists **Tyrant**, enabled.
75. Species → Allosaurus Anax → **Open in Blender** (skin Base): it lands as a new scene *Tyrant · game · Allosaurus Anax
    Base* in the open file (your other scenes untouched). Bones are plain (no spheres), the model is
    smooth (no cracks at hard edges), Edit Mode shows UV seams, Material Preview looks like the game.
76. Tyrant panel (N → Tyrant) → **Growth** 0: baby shape, infant textures, baby proportions. Compare with a baby in the
    Nursery. Growth back to 1.
77. Sculpt a change; **Send to Tyrant** → choose a mod and the species model (or a skin) → the panel shows the LODs built.
    Switch to Tyrant: the mod editor's model page shows the sculpt (no restart, no manual refresh).
76b. **Real size.** Mod with the species model as destination → Open in Blender: the armature object's scale is the
    adult's size in game (its sex multiplier); **Growth** 0 shrinks it to the hatchling's. Size box → **Adult size ×**
    1.2: the model grows at once. **Send to Tyrant**: the mod's Size card shows 1.2, and the sent model is not scaled.
    The send is a change from outside the app: the mod reloads and Undo is greyed out. **↺** on Adult size × puts 1
    back (or Adult size × 1 in Blender and Send again). On a skin destination the Size fields are greyed out with "Sizes apply to the whole species; set them
    in the app."
    - **Past 2×.** Destination a species (or **Send to Tyrant → New mod…**): **Adult size ×** 4. The model keeps
      growing past 2× (an adult male T. rex is 4 times the game's), and the Size box has no note: the size limit is
      automatic. **Send to Tyrant**: the report has no size-limit line, the species' Size card shows Adult 4, its
      smallest/biggest line says about 5× for the biggest adult, and Check has no size error (only the past-2× warning).
    - **Past 100×.** In Blender **Adult size ×** 100 and **Male size ×** 100: the Size box says only "In game this is
      capped at 100×." **Send to Tyrant**: Check on the Size card has the error "The biggest … can reach …× a normal …
      (adult 100 × male 100 × …), more than Tyrant's 100× limit; lower the adult size or the size ranges."
77b. Tyrant panel -> **Sex** Female: her maps show and (Allosaurus Anax) her adult keeps part of the Adolescent shape,
    like a female in the Nursery; Male puts it back. Open in Blender -> Options -> Sex starts as the female.
78. Save the file (Ctrl+S), close Blender. From the mod's model page → **Open in Blender**: Blender starts with that file and
    the model's scene, with the sculpt.
79. With Blender open: **Open in Blender** on another species → a second Tyrant scene is added to the same file, no dialog,
    no second Blender window; **Open in Blender** on the first one again switches back to its scene. **Start fresh** keeps
    the old scene as *… (old)*.
79b. Assets -> Browse -> any GameObject: an animal prefab offers **Open in Blender** with its skins; a fence or building
    opens as *Tyrant · object · <name>* with its pictures (Send to Tyrant says objects are for reference).
80. **(game, ask first)** Install the mod: the sculpt shows in game.
81. Ultimasaurus: in the file with the JWE mesh, open `ultimasaurus-allo`'s skin from Tyrant (a new scene), bring the JWE
    mesh into that scene (Object → Link/Transfer Data → Link Objects to Scene, or Append), give it an Armature
    modifier on the Tyrant armature, **Send to Tyrant**: only the Tyrant rig and its meshes went (no physics boxes, no
    airlift straps); the report names any bones it dropped.
82. **Painted texture.** Open a skin of a mod in Blender, Texture Paint a stripe on the body (do not save the image), Send.
    The panel says `Images: diffuse (skin maps (male))`; the skin page in Tyrant shows the stripe; in game the skin has it.
83. **Nothing changed.** Send again without painting: no `Images:` line.
84. **Use game material.** Import a ported mesh with its own Principled material into the Tyrant scene, add an Armature
    modifier on the Tyrant rig, select it and press **Use game material**: it shows the skin's colours and the note box
    lists what was plugged in. Send without removing Tyrant's own mesh: Send stops with "one texture set… remove the mesh
    you replace".
85. **Checks.** Remove the ported mesh's Armature modifier: the panel lists it under "not deformed by the Tyrant rig" and
    Send says how to add the modifier.
86. **FBX in.** Export a species from Blender as FBX (File -> Export -> FBX, Armature + Mesh) and add it to a skin with
    **Add model** (pick the .fbx): it builds like a glb; edit and re-export the FBX: the model page offers to import it again.
87. **FBX out.** Assets -> pick a prefab -> Model format **FBX** -> Export selected: an .fbx (no .glb) with its textures/
    folder; it opens in Blender with plain bones and the growth shape keys. Species pack with **glb + FBX**: both.
88. **IK controls.** Species → Carcharodontosaurus → Open in Blender (Options: *IK controls* ticked): the armature shows a
    yellow box at the head, a cross in front of the face, blue/red circles under the feet and spheres in front of the knees.
    Nothing moved compared with opening it without IK.
89. Pose mode: drag `ctrl_foot.L` up and forward: the leg bends, the knee points toward its sphere, the heel stays on the
    circle; rotate the circle: the foot rolls around the ground point. Drag `ctrl_head`: the neck follows; raise **Aim**
    and move `ctrl_look`: the head turns to it.
90. Set **Leg L: IK** to 0: the leg drops to its rest pose (right after opening, its prefab stance is held by the
    control). Rotate the femur by hand, **Snap controls to pose**, set IK back to 1: the leg does not jump.
91. Key `ctrl_foot.L` at frames 1 and 20, **Bake frame range**: the leg plays the same with IK at 0; **Reset pose** (or
    Alt+G/R/S on every bone) returns to rest and the IK stays lined up; Growth is kept.
92. Growth to 0: the controls stay on the feet and head; your rotations stay. **Send to Tyrant** with the leg posed: the
    pose and the Growth are the same afterwards and the model builds as before (no IK bones in the report).
93. Open a model with *IK controls* unticked: no controls; **Add IK controls** in the panel builds them; **Remove IK
    controls** takes them away. Species tab → Carcharodontosaurus → **IK chains…** lists Head, Leg L, Leg R;
    `tyrant species ik carcharodontosaurus` prints the same.

94. Open Allosaurus Anax in Blender: **Start rig edit**, move `Neck.002` forward and lower `Calve.L` and `Calve.R`, then
    **Apply rig edit**: nothing jumps, the mesh follows, the IK controls sit on the new feet, and the panel lists the edited
    bones with a warning for `Neck.002` (growth).
95. **Send to Tyrant** to a skin: the skin page's **Rig edit** box lists the bones; `tyrant mod rig <mod> "Allosaurus Anax"
    --skin <id>` prints the same. **Check** shows the animation and growth notes.
96. In game: the skin's Anax has the longer neck and legs, a base-skin Anax next to it is unchanged, both walk normally,
    and the feet plant on the ground (if not, note it: FABRIK leg lengths).
97. A baby on that skin keeps the proportions as it grows.
98. **Rig edit only (keep the game's mesh)** to the species model: base-skin Anaxes stretch with the bones; the model page
    says *Rig edit only*.
99. Two mods with a rig edit on Anax: the Mods tab notes the overridden one; reorder them and the other wins.
100. **Clear rig edit** in Blender, then Send: the skin's rig edit is gone (its page says *No rig edit*).

101. Species tab → Carcharodontosaurus → **Animations…**: the list shows its animations with lengths, *loops* and
    *travels*; search filters it. Tick LocWalk and a roar, **Open in Blender with these**: both are Actions; LocWalk plays
    and walks off like in the game; **In place** keeps it on the spot.
102. Compare Carch's walk and roar in Blender with the game (same rhythm, jaw and tail motion).
103. Open a rig-edited Anax (longer neck) and **Add animations…** a walk: the edited neck walks like the game shows it;
    **Growth** to 0 still makes the baby while it plays.
104. **Move to IK controls**, nudge a foot control, **Bake frame range**: the edited walk plays without the controls.
105. **Export animations…** two animations as FBX (one file each): open one in Blender (File → Import → FBX) and, if you
    have it, in Better FBX: the model and its animation take play.
106. Species pack with **With animations** ticked: the pack has an animations folder in the pack's format.
107. Open Camarasaurus with **Choose animations… → Select all → Clear**, then tick LocWalk and LocSwim: both play like the
    game (body level, neck forward; the swim paddles), and while they play the foot and head controls move with them.
108. Update the add-on from the Blender card while Blender is open, then Open in Blender: Blender says to restart it.
109. Mod editor → **Sounds +** → Allosaurus Anax → **Replace from folder…** on the Ultimasaurus pack: 6 sounds matched
    (Growl 1sec 15 files, Angry 7, Broadcast A/B, Social call, Social response), none left out; **Replace 6 sounds**,
    **Undo** takes all six back, **Redo**; installed, the Anax growls with the pack's takes in game.

**Shell (tabs, log, preferences):**

- Open Assets twice (dock, then **+**): two tabs, the second titled *Assets (2)*. Filter one; switch away and back: the
  filter is still there. **Ctrl+Tab** cycles; **Ctrl+W** closes; Home has no close button.
- Start an asset export in one Assets tab and switch to Home: when it finishes, the Assets tab shows ⚠ if it had warnings.
- **Ctrl+L** opens the log; drag its edge to resize; **View ▸ Log at the side** moves it; **Clear** empties only that tab.
- **Edit ▸ Preferences**: untick *Show the intro on Home* (the card goes; **i** brings it back); untick *Reopen my tabs on
  start*, restart: only Home opens. Tick it again, open a few tabs, restart: they come back.
- **File ▸ Open workspace…** from the Data tab opens another workspace; **Help ▸ Show studio.log** reveals the log file;
  **Help ▸ About Tyrant** shows the version.
- Narrow the window to about 700 px: the tab strip scrolls, the intro and dock still fit.

**Mod editor:**

- Mods tab → **Open** a mod with skins: it opens in its own tab named after the mod; the side list shows Mod details, the skins, the replacements and Check (with a ⚠ count when Check found something).
- Rename a skin: the side list updates; **Ctrl+Z** puts the old name back, **Ctrl+Y** redoes it. Ctrl+Z inside a text field undoes the typing only.
- Replace a skin's male normal with a PNG: its thumbnail appears; **Use base** clears it (refused for the skin's last file).
- **Colours** on Normal: untick *From base skin* on Colour A, pick a colour: the preview strip shows six animals in it; **↻** shows six others. Switch to **Albino** and set **Eyes**.
- Edit the mod's `mod.json` in a text editor, switch to another tab and back: the editor reloads it and the log says so.
- **Remove skin…** with *Also delete its files*: the skin and its PNGs go; `tyrant mod show <id>` lists what is left.

## Editable starting skin

110. New species from Allosaurus Anax with **Copy a skin** → Carcharodontosaurus / Alt 1: the side list shows its
     skin with a *Starting skin* tag; its page says *Starting skin of … · copied from Carcharodontosaurus* and lists
     every map; Check notes the Carch textures need the Carch model.
111. Give that starting skin the Carch model, repaint its diffuse, install: in the Nursery the species' first skin
     is yours, with its name and swatch.
112. Save the park, reload: the animal keeps the starting skin.
113. Add a second skin to the species (base 0) without a normal map: in game it wears the starting skin's normal.
114. **Render from 3D…** on the starting skin's Portraits card: the portraits use its PNGs and model.
115. Remove the starting skin: the dialog says the species will start with its template's game skin; in game it
     does, and the saved park still loads.
116. On that species, **Make an editable starting skin** with **My own PNGs**: the new skin gets a fresh id and works.
117. CLI: `tyrant mod add-species … --start-from Carcharodontosaurus/1` prints *Starting skin: <id> (<name>).*
118. On a new species with a starting skin, add a second skin, give an animal that skin, save, then remove the skin and
     load the save: the animal looks like the starting skin (its textures, model and colours), not the template.
119. On an older species with species portraits, **Make an editable starting skin** and give it one portrait: in game
     the other species portraits still show; a second skin based on 0 shows the starting skin's portrait in the app and game.
120. On a species with two skins and a sound, **Delete species…**: the dialog lists the skins and the sound; after
     **Delete species** the species and its skins leave the side list, and its files are in the Recycle Bin.
121. With a second workspace mod that has a skin for that species, the dialog names that mod; after deleting, Check
     on the second mod reports its skin's species is missing, and in game only that skin is skipped.
122. On a custom species page, **Nursery picture → Choose PNG…** with a 512×256 PNG and **Paleopedia picture → Choose
     PNG…** with a 16:9 PNG: in game the species' Nursery card and the Nursery species panel show the first. Open the
     template's Paleopedia page first, then the species' **Open Paleopedia** in the Nursery: the page should show the
     species' genus, name and description with the second picture, and the template's page still shows its own picture.
     The MelonLoader log has either `Open Paleopedia shows …'s own page` or `Open Paleopedia showed … instead of …`; note
     which, with its `set with … by …` part. Press it again: no second line for that species. **Use template picture** on
     each brings the template's back. With more than 5 skins the Nursery skin row has ‹ › buttons at its ends; each press
     goes to the next or previous page of 5 (pages start at skins 1, 6, 11…, the last page ends at the last skin, so after
     a wheel scroll a press can move fewer than 5), and a button greys out at its end; the wheel still scrolls it.
     Opening **All skins** writes no `onValueChanged` warning to the MelonLoader log.
123. On a species with a starting skin and a second skin with only a diffuse PNG, **Make default** on the second skin:
     after confirming it is tagged *starting skin* and listed first and looks the same; in game a new animal of the species
     starts with it, and the old starting skin is still in the skin picker.

## Skin materials and iridescence

Needs a data dump, an asset index and the game. Steps marked **(game)** start the game.

124. Mod editor → a Titanoboa skin → **Material**: the card says *Material: Titanoboa*. Tick **Iridescence**, press
     **Real iridescence (thin film)** (420 nm), set **Varies between animals** to 15 %, **Where** → **Everywhere**: the 3D view above shimmers
     and turning the view changes the colours. A **Smoothness** override changes the preview's shine (it is a multiplier on the extra map's).
125. **(game)** Install. Titanoboa is a vivarium species (vivarium animals are species of their own): a vivarium with several
     of that skin: they shimmer, two animals differ slightly, and `MelonLoader\Latest.log` has no "is not this animal's material"
     warning (a vivarium prefab's material may be named differently). Then the same on a park species (a Carcharodontosaurus
     skin with its own **Material**): several in a habitat shimmer and differ slightly.
126. **(game)** The Nursery hologram of that park skin shows the shimmer.
127. **(game)** `MelonLoader\Latest.log` has one line like `materials on Titanoboa (…)` for the skin.
128. **(game)** A species-level shimmer: **+ Add** under **Species materials**, Titanoboa, strength 0.4, **Everywhere**: vanilla
     Titanoboa skins shimmer, and a skin with its own **Material** wins over it.
129. **(game)** Strength per mutation: **Albino** at 0 on a skin that shimmers: an albino animal has no sheen, the others do.
130. **(game)** Save the park, reload: the shimmer looks the same on every animal (each animal's spread is stable).
131. **(game)** Compare the app preview with the game for a **Smoothness** override (they are close, not identical).
132. **(game)** Remove the mod from the game: every animal is vanilla and the park loads with no error.
133. **(game)** A Microraptor species-level material with strength 0: no sheen on it in the game.
134. Import a ramp image and a mask image (**Import image**): they appear as `materials/skins/<skin>/iridescence-ramp.png` and
     `iridescence-mask.png` in the mod folder; **Check** is clean. Choose **From a map channel** on a skin with no map of its own:
     **Check** is still clean, and the 3D view (and the game) take the mask from the base skin's map.
135. CLI: `tyrant mod materials <mod> <skin> --show` prints the JSON; `--clear` empties the card.
136. **(game)** In the Nursery, pick the park skin with a **Material** (it shimmers), then cycle to a vanilla skin of the same
     species: the next vanilla skin looks vanilla (no sheen, no changed shine, rim or fur left from the previous skin), and
     cycling back shows the shimmer again.
137. Share the mod with an imported ramp image (step 134): Mod → **Export for sharing…** with and without **Include the original
     PNGs**, then Mods → **Add mod from zip…** with each zip in another workspace: the skin's 3D view shimmers with the
     imported ramp, `materials/skins/<skin>/iridescence-ramp.png` is in the mod folder and **Check** is clean. **(game)** Unzip
     one into the game folder: the animal shimmers with that ramp.
138. Re-import a different ramp image on the same skin: the 3D view shows the new colours without reopening the mod.
139. On the **Material** card of a skin based on Microraptor's vanilla skin, **Iridescence** is ticked as the game's
     (strength *game's, 25 %*) and the 3D view shimmers with no mod strength; on a species page (**Species materials**) it is
     unticked and says *Game's (only some skins shimmer)*.

## In-game live editor

Needs the game and a Tyrant Framework installed from this build. Steps marked **(app)** are in the Tyrant app.

140. **(game)** Open a park with Titanoboas. Click one: its info panel has a **T** button at the bottom, beside **Sell** and **Move**, clear of the panel's close X (the same in the vivarium's panel). Click it: a window opens
     on that animal, on **This animal**. Drag it by its title, resize it from the corner (it stops at 300 × 360). The **T**
     again closes it. Close and reopen the park, open it again: it is where you left it.
     - A vivarium animal's panel has the **T** too, and opens the editor on that animal.
     - **Nursery:** pick Titanoboa. A **T** sits right of the animation list (**Fidget**); click it: the window opens on the
       preview animal, on **Whole skin**. The first scope button reads **Next created**; in a park never saved it is greyed
       out and the status line says *Save the park once to give a new animal its own look.* Change the sex: the window stays on the same look. Change the skin with an unsaved change:
       it asks first; **Discard** follows the new skin, **Keep editing** stays on the old look until **Save** or **Reset**,
       then follows. Close the Nursery (also with Esc, or another management tab): the window says the Nursery was
       closed; with an unsaved change it says the changes are kept, and **Save** still writes the skin's look.
     - The Nursery's grid button next to **Design** shows on a species with only a few skins too, and opens **All skins**.
     - No top-bar button. If a panel moved in a game update, the log has one warning naming it, with a short hierarchy.
141. **(game)** On one Titanoboa, **This animal**, tab **Iridescence**: move strength and thickness (type values too); only that
     animal changes. Switch to **Whole skin**: every animal wearing the skin changes with it.
142. **(game)** **Save** on **This animal**, save the park, reload it: the look is still there and
     `UserData/Tyrant/Looks/<save>.json` (named after the save file) has the animal's entry (the park save has nothing new). Sell
     the animal, save the park: its entry (and its `Looks/<save>/<id>/` folder) is gone. Then load another park and come back
     (a scene reload), sell a second animal with a look and save: its entry is dropped too.
     - In a new park, **This animal** is greyed out until the park's first save.
     - **Save As** under a new name: `Looks/<new name>.json` appears with the same looks, the exported images are copied into
       `Looks/<new name>/<id>/`, and the old save's file is unchanged. Change a look, save again, load the old save: it has
       the old look.
     - Two saves of parks with the same name keep separate looks. Delete a save in the game's load menu: its looks file and
       folder go, the other saves' stay.
143. **(game)** Save a vanilla skin of a species no mod touches: a `vanilla-looks` folder appears in the game folder's
     `UserData/Tyrant/Mods` (not the game's own `Mods` folder, which holds the MelonLoader mods), the app's **Mods** tab lists
     it as **Vanilla Looks**, and it loads last; its look shows on a second animal and after a restart. With that folder's
     `mod.json` broken, a save into it says Vanilla Looks is turned off or broken instead of "Saved".
144. **(game)** Save into a mod skin made by someone else: the change lands in that mod's folder in the game, not the workspace.
145. **(game)** On a T. rex with a vanilla skin, **Whole skin**, tab **Iridescence**, **Mask** **Everywhere**: **Export mask PNG**
     says *Exported Tyrannosaurus <skin> iridescence mask.png to UserData/Tyrant/Masks. Edit it, then Reload images.*; the
     file is all white, the size of the skin's map, and **Mask** shows **PNG** on it. **Open folder** opens Masks in File Explorer.
     Paint part of the PNG black, press **Reload images**: the animals update. Export again: the new file ends in ` 2`, the
     first is unchanged. **Save**: the look's folder in `vanilla-looks` has `iridescence-mask.png` with your edit, and the
     files in Masks stay.
     - **Shimmer colours** **Colours**: **Export colours PNG** writes `… colours.png` (a 256 × 8 strip) and shimmer colours
       switch to **PNG** on it. On **Game's** it says the game's colours stay the game's. On the Fur tab the button is gone.
     - Export, then click another animal's **T** (or close the window) without **Save**: **Discard changes?** appears; after
       **Discard** the saved look and its `iridescence-mask.png` are unchanged, and the export is still in Masks.
     - On **This animal**, an animal named *Rexy*: the export is named `Tyrannosaurus <skin> Rexy … .png`, and after **Save**
       `Looks/<save>.json` names it as `Masks/…`.
     - With no PNG anywhere, **PNG** says *No PNG yet: put one in Masks (Open folder), then Reload images.* in full.
     - The round **i** beside **Variation between animals**, **Mask** and the others opens its explanation under the row; a
       second **i** closes the first; it stays open across a redraw. In the Nursery, **Variation between animals** can be
       changed on **Whole skin**.
146. **(game)** Change a value, then click the **T** in another animal's panel: it asks about the unsaved change (keep or
     discard). Selecting another animal without its **T** changes nothing. Same prompt on closing the window.
147. **(game)** The vivarium species check: a pooled vivarium animal with a vanilla skin looks vanilla (no sheen from another
     animal's look), and an animal with a look keeps it after being moved.
148. **(app)** After steps 143 or 144, **Install** the mod (or **Remove from game**): the **Bring in looks made in the game?** dialog lists the
     changed folders. Bring one in: it appears in the workspace mod (**Vanilla skin materials** for a vanilla skin). When both
     sides changed, **Game's** and **Project's** each win as chosen.
149. **(app)** `vanilla-looks` is listed as a game-only mod with **Copy to workspace first**. CLI: `tyrant mod looks <mod>` lists
     the folders; `tyrant mod install <mod>` stops with `GAME_LOOKS_PENDING` until `--bring-in-looks` or `--discard-game-looks`.
150. **(app)** **Uninstall from game**: the dialog asks first and says the looks and masks are kept; afterwards `UserData/Tyrant/Looks`
     and `UserData/Tyrant/Masks` are still there. **(game)** Remove Tyrant:
     the park loads vanilla, with no error.
151. **(game)** Grow fur: with the game's Fur graphics setting on (tessellation), open the Nursery on Ouranosaurus, click
     **T**, choose **Whole species**, then **Fur** → **Grow fur** **On**: fur appears over the whole body at once, and
     **Length** shows 0.15. Change **Length** and **Droop**: the fur follows. **Off**: the bare skin is back. **On** again,
     **Save**, close the Nursery and place an Ouranosaurus: it has fur; the species' `materials.json` (in **Vanilla Looks**
     when no mod set that species) has `"fur": { "grow": true }`. Turn the Fur graphics setting's
     tessellation off: the fur goes, the status line in the editor says grown fur needs tessellated fur, and
     `Latest.log` has one warning about it.
     - Masks on a furless species: with tessellation on again, **Export mask PNG**, paint the tail black in the red channel
       (and the head grey), put it in as the fur mask (**PNG**), **Reload images**: no fur on the tail and shorter fur on the
       head. `Latest.log` says once that fur masks are on for the Ouranosaurus material.
152. **(game)** Next created: save the park, open the Nursery on an Allosaurus (male), click **T**, choose **Next created**
     (the status line says it saves to the next Allosaurus you incubate). Change the iridescence strength or a fur setting:
     the preview shows it. **Save**: the status line says *Saved for the next Allosaurus you incubate.* and the preview keeps
     the look.
     - Have an older Allosaurus already waiting in the holder; place it now: it keeps the vanilla look.
     - **Incubate**: the status line says *Bound to <name>, incubating.*, `Latest.log` says the look is bound, and
       `UserData/Tyrant/Looks/<save>.json` has an `"incubating"` entry. The window's draft starts again empty.
     - Incubate a second male Allosaurus: nothing is bound to it.
     - Save the park and load it again while the first one still incubates (or waits in the holder): the `"incubating"`
       entry is still there.
     - Place the first one: it shows the look, `Latest.log` says the look went to the placed animal, and the file has it
       under `"animals"` (its id); after the next park save it is no longer under `"incubating"`. Place the second one:
       vanilla look.
     - Bind a look, then quit to the menu without saving and load the save again: the `"incubating"` entry is gone (the
       log says so), and the next animal incubated and placed has the vanilla look, whatever its species.
     - Arm a look again and leave the park without incubating: back in the park, an incubation gets nothing (an armed look
       is never saved). Bind one, then cancel or sell that animal from the holder and save: the `"incubating"` entry goes.
153. **(game)** Presets: open the Nursery on an Ouranosaurus, click **T**, **Whole species**, tab **Iridescence**. The **Preset** row
     lists the shimmering species by name (Microraptor, Velociraptor, Oviraptor, Edmontosaurus, … from the game's data). Pick
     **Microraptor** and **Apply**: the preview shimmers with Microraptor's blue sheen (on a first use the status line may say
     *Loading Microraptor's look…* for a moment, then it applies), **Shimmer colours** shows **Species** ‹ Microraptor › and **Mask**
     **Everywhere** (Microraptor's mask is painted for Microraptor's body),
     and the shaping shows Microraptor's numbers. Move **Strength**: it follows. **Save**, close the Nursery, place an
     Ouranosaurus: it shimmers. The species' `materials.json` has `"ramp": { "species": "Microraptor" }` and
     `"mask": "everywhere"`, and no image of Microraptor's is in the mod folder. On a Microraptor skin the same preset keeps
     `"mask": { "species": "Microraptor" }`. Restart the game and open the Nursery on Ouranosaurus without opening the
     editor: the preview shimmers once Tyrant's copy is ready (for a moment it shows the game's own). Wait in the park with no
     Microraptor for a minute: the sheen stays (Tyrant's copy). `Latest.log` has one line saying Microraptor's look is ready.
     - Tab **Fur**, on an Allosaurus (tessellated fur on): pick a furred species in **Preset**, **Apply**: **Grow fur** is on,
       **Length**, **Droop**, wind and droop direction show that species' values; the fur mask is unchanged. Tweak **Length**,
       **Save**: a placed Allosaurus has the fur.
     - **Reset** after an **Apply** goes back to the saved look. **Export mask PNG** with a species mask says it stays a reference.
     - Fur tab on a furless species with **Grow fur** on and no fur mask: **Export mask PNG** writes an all-white
       `… fur mask.png` into Masks, the size of the animal's diffuse map; the fur stays (paint black where it should not grow).
154. **(app)** Material card of a skin: **Start from a species…** → Microraptor fills **Colours** and **Where** with **Species**
     (Microraptor), the shaping and strength; the 3D view shimmers with Microraptor's ramp. **Check** is clean; edit the
     species' id in `materials.json` to `Microraptorr`: **Check** reports it is not in the game data. In the **Fur** group,
     **Start from a species…** ticks **Grow fur** and fills the fur settings. CLI:
     `tyrant mod materials <mod> <skin> --preset Microraptor --kind iridescence`, then `--show`: the same block.
155. **(game)** Shimmer colours: open the editor on a placed animal, **This animal**, tab **Iridescence**, **On**. Under
     **Shimmer colours** pick **Game's**, then **Colours**: a strip shows Microraptor's blues (`#39149c` → `#2e6be1`), two swatches, the colour
     square and the hue strip. Press **-** once: one colour, a single tone; drag the square and the hue strip: the animal
     follows smoothly and the swatch, strip and hex box follow. Type `#20c060` in the box and press Enter: it applies; type
     `blue`: the box shows the colour again. **+** three times (four colours), click a swatch, change it. Shrink the window to
     its smallest: the square still fits. **Save**, save the park, quit to the menu and load it: the animal has the four
     colours, and `UserData/Tyrant/Looks/<save>.json` has `"ramp": { "stops": [4 colours] }`. **Thin film** then **Colours**
     starts from the film's colours (8); **Reset** goes back. Do the same on **Whole skin** of a mod skin and **Save**: in
     the app, that skin's material card shows the four colours in **Colours**. Give it 10 colours in the app and save: the
     window shows *Colour 1 of 10*, **+** is off, and an edit there keeps all 10 in `materials.json`.
155b. **(app, game)** Baby looks: in the app, give Acrocanthosaurus a **Species materials** block (or a skin's **Material**):
     tick **Iridescence**, pick **Real iridescence (thin film)**, set **Strength** 0 and **Baby strength** 0.3; in the **Fur**
     group pick **Fur on** → **Adults** (the fur length becomes 0.15). Save: `materials.json` has `"strength": 0,
     "babyStrength": 0.3` and `"fur": { "age": "adults" }`; **Check** is clean (no *strength is 0 everywhere*). CLI:
     `tyrant mod materials <mod> --species Acrocanthosaurus --show` prints the same. Install, start the game with tessellated
     fur on, and incubate an Acrocanthosaurus. The hatchling shimmers and has no fluff (its baby fur is gone); as it grows,
     the shimmer fades out and fur grows in over the whole body; the grown animal has fur and no shimmer. In the window
     (**T** on it, the block's scope) the Iridescence tab shows **On** with **Baby strength** 0.3, and the Fur tab **Fur on**
     **Adults**. **Game's** under **Fur on** puts the baby fluff back and takes the adult fur away; **Off** under
     Iridescence takes the baby shimmer away (and **On** brings it back). A vanilla Acrocanthosaurus (no mod) keeps its
     baby fluff and never shimmers.

## Animal sizes

Needs the game. Steps marked **(game)** start the game.

156. **(game)** In a mod, set the T. rex's sizes to adult 0.8 and baby 0.2, and on its Size card its **Nursery size
     slider range** to 50% to 150% (beside it: `→ 0.4× to 1.2× a normal Tyrannosaurus`): a file `sizes/tyrannosaurus.json` with
     `{ "format": 1, "target": "Tyrannosaurus", "adult": 0.8, "baby": 0.2, "nursery": [0.5, 1.5] }`. Install it, turn on
     the game's size editing (the Nursery's **Customize size**), and open a park.
     - `MelonLoader\Latest.log` has `Nursery size slider ranges: Tyrannosaurus 0.5 to 1.5; uncustomised eggs and other
       species keep the game's range.` and `Tyrannosaurus: sizes applied (adult 0.8, baby 0.2, …)`, and no warning about
       the slider or the game's limit.
     - Incubate a T. rex with the size slider at its left end (the readout shows 0.50), one at its right end (1.50),
       and one with **Customize size** off: the uncustomised one is a normal-sized T. rex (its random size stays in the
       game's 0.925 to 1.075, not the slider's range).
     - Select another species in the Nursery (an Allosaurus): its slider readout goes from 0.93 to 1.08, the game's.
       Back on the T. rex it is 0.50 to 1.50 again.
     - Place them: the hatchlings are about a fifth of their adult size; grown, the 1.50 one is about three times the
       0.50 one, and a T. rex is about 0.8 of a vanilla one. The animals neither float nor sink.
     - Save the park, quit to the menu and load it: every T. rex has the same size as before, and the log has no new
       warning. Remove the mod and load the park again: the uncustomised T. rex is back to a vanilla size. The 0.50 and
       1.50 ones keep the genetic size the slider gave them (it is saved with each animal), so grown they are about 0.5
       and 1.5 of a vanilla T. rex.
156b. **(game, long)** Breeding: on the T. rex's Size card set **Breeding size range** to 50% to 150%, install, and open
     a park with a T. rex pair. The log has `Breeding size ranges: Tyrannosaurus 0.5 to 1.5; other species keep the game's
     range.` Bred T. rex young spread wider in size than the game's 0.85 to 1.15; another species' bred young stay in the
     game's range.
157. **(game)** Size limit (automatic): on the T. rex's Size card set **Adult size ×** to 2.63 and its **Nursery size
     slider range** to 72.5% to 500% (or `tyrant mod size <mod> Tyrannosaurus --adult 2.63 --nursery 0.725,5`). Beside
     the range: `→ 1.9× to 13.2× a normal Tyrannosaurus`; under the size bar: "Smallest hatchling …×, biggest adult …×
     a normal Tyrannosaurus". There is no Size limit row. Check warns that Tyrannosaurus can grow past the game's normal
     2× limit, and shows no error. Install it and open a park.
     - `MelonLoader\Latest.log` has `Animal size limits follow their species' sizes (the game's, 0.05 to 2, for the
       other species).`, `Tyrannosaurus: size limit 0.05 to … (from its sizes).`, no warning that animals keep the
       game's size limit, and `Tyrannosaurus: sizes applied (adult 2.63, …)` with no "would pass" warning.
     - Incubate a T. rex with the slider at its right end and place it: grown, it is about 13 times a vanilla one (not
       stopped at twice). Other species are their normal size.
     - Let it walk and eat for a few minutes: the log has no `has invalid scale` error spam.
     - Set the Nursery maximum to 4000%: Check now reports "The biggest Tyrannosaurus can reach …× a normal Tyrannosaurus
       (adult 2.63 × female … × Nursery slider up to 40), more than Tyrant's 100× limit; lower the adult size or the size
       ranges." (the female's number is the T. rex skin's own female size; the factors multiply out to the first number),
       and Install refuses. Set **Adult size ×** back to 0.8 and **↺** the Nursery range, install, and load the park: the
       log has no `Animal size limits` line, the T. rex is back to 0.8 of a vanilla one, and there is still no error
       spam.
     - A sizes file from an older Tyrant with `"limit": [0.05, 20]`: Check warns "The size limit is automatic now; this
       file's limit is ignored and is removed the next time you save.", and a change on its Size card removes the key.
158. **(game)** A custom species' own call: in a mod with a species copied from Carcharodontosaurus, mod editor → **Sounds +**
     → under **This mod's species** pick it by name: the list says it plays Carcharodontosaurus' sounds. **Replace…** on the
     social call, **Only <its name>** (the default), choose a file, **Add to mod**: mod.json has
     `"species": "tyrant.<mod-id>.<species-id>"`, and the species page's **Sounds** section lists it with its file and
     volume (**Edit** opens it; its **+ Add** opens the list on this species). Check shows no problem for it. Install and
     open a park with both the custom species and a vanilla Carcharodontosaurus: the custom one calls with your file
     (the log has `Replaced … for tyrant.<mod-id>.<species-id>`), the Carcharodontosaurus keeps the game's call.
159. **(game)** Paleopedia text: on a custom species page, **Paleopedia text** in English, type a description and character
     notes, **Save species**. Pick **French**: the fields show the English greyed out with **Uses English**. Type a French
     description only, save; the picker says *French (translated)*. Install: in English the species' Paleopedia page shows
     both English texts; switch the game to French: the description is the French one and the character notes are still
     the English ones. **Use English** on the French description and save: in French the page shows the English again.
160. **(game)** Social settings: Workspace → run the data dump again. A custom species page's **Social** card now shows
     **Males, fewest** and the rest with the template's values (not "run the data dump again"). Set **Females, most** to
     a number bigger than the template's and **Leader** to Matriarch, **Save species**, install. In game the species'
     Nursery/info social needs reflect the new group size, and the log has no animal field errors. Setting a fewest above
     its most shows a warning on the card.
161. **(game)** Grow fur and shimmer on a custom species with a starting skin copied from a furless template (e.g. one made
     from Allosaurus Anax or Tyrannosaurus): the Nursery preview's **T** → Fur → **Grow fur** on, Length 0.3: fur shows, as
     on the vanilla template. Save it as **Whole species**, reload the park: hatched animals of the species keep the fur
     (the skin's own blank fur PNGs do not cover it). Iridescence tab on the same species with **Shimmer colours: Game's**:
     a note says the template has no shimmer colours of its own; **Colours** or **Thin film** shows a shimmer.
162. Template pictures: on a custom species page based on Parasaurolophus Cyrtocristatus, **Nursery picture → Save template
     picture…** offers `Parasaurolophus Cyrtocristatus nursery picture.png`; cancel: nothing is saved and nothing is logged.
     Save it to a folder outside the workspace: the log says `Saved Parasaurolophus Cyrtocristatus's Nursery picture
     (512×256) to …`, and the PNG is the animal on a transparent background. **Paleopedia picture → Save template
     picture…** saves the 2048×1152 Paleopedia scene (its texture is misspelled in the game; it is still found). Saving
     into the workspace's `mods` folder is refused ("… not to be shared or put in a mod"). The mod folder, Check and an
     export have no trace of the pictures. From the CLI, `tyrant species save-picture "Allosaurus Anax" --paleopedia
     --out <FILE.png>` prints the same kind of line.
163. **(game)** Rig edit from the model file. In Blender make a rig edit (Start rig edit, move and scale a few bones, Apply),
     then **Export model for Tyrant…** as FBX: `<name>.fbx` and `<name>.fbx.rig.json` appear together. In the app, on
     another mod's species, **Replace…** the model with that FBX: the preview says *From <name>.fbx.rig.json* and lists
     the bones from the `.rig.json`. If the mod already had a rig edit, the choice *Use the model's rig edit / Keep the
     current one* shows; use the model's. Add it, install, and check in game that the animal has the edited bones.
     `tyrant mod replace-model <mod> <species> <file.fbx> --dry-run` prints the same bones and saves nothing. Then
     export plain from File → Export (FBX), **Re-import**: the preview reads the bones instead and warns that the scale
     is dropped (when the current rig edit had one).
164. **(game)** The model page wears the mod's skins. In a mod with a replacement Ultimasaurus model and the Chaos Effect skin, open
     **Models** → Ultimasaurus: above the preview a **Skin** picker opens on the species' starting skin, or the first skin when none
     is marked; pick **Chaos Effect** and the model shows Chaos Effect's maps (its patterns and colours, not the template's). Click
     **LOD 1** and **LOD 2**: the same skin on each level of detail. Pick **Game's materials**: the model shows the template's
     textures only, without Chaos Effect's maps. Open another model and come back: the pick is remembered while the app is open. A model
     with problems (no built levels of detail) says why instead of showing the game's.
165. **(game)** Skin picker order. In a mod with the Ultimasaurus species (editable starting skin and a Chaos Effect skin), on its
     page drag **Chaos Effect** to second place in the Skins list, install, open the Nursery: the picker shows that order.
166. **(game)** Click every thumbnail in the picker: the preview and the name match the thumbnail you clicked.
167. **(game)** Switch sex and move the maturity slider: the picker order stays.
168. **(game)** Place an animal on a moved skin, save the park, reload: it keeps its skin.
169. **(game)** **Make default** on another skin: the new and old starting skins swap places in the Skins list and in the Nursery picker.
170. **(game)** With more than 5 skins, the page arrows step through the new order and the page of the selected skin shows.
171. **(game)** The All skins grid follows the order.
172. **(game)** A species with no saved order, and another mod's species, look as before.
173. CLI: `tyrant mod skin-order <MOD> <SPECIES-ID>` lists the same order as the app, and `tyrant mod set-skin-order <MOD> <SPECIES-ID> <SKIN>...`
     changes it; the app's Skins list shows the change after a reload.
174. **(game)** With a mod that adds skins and a species installed, **Run data dump**: MelonLoader's log says the framework applies no mods this time, and `<workspace>\data` has no `tyrant.*` species and no "(skin from a removed mod)" skin. Start the game normally afterwards: the mod is back.

## Lighting (translucency and fur sheen)

175. Make a fresh data dump (Workspace → **Run data dump**) on the updated game. A species' **Species materials** page shows a
     **Lighting** card with the game's presets in **Start from**, and the slot line (e.g. "this mod uses 0 · the game 7 · 8 free").
176. With an old dump (before the update) the card says to run a new data dump, and the sliders still work.
177. **(game)** Species materials → Lighting → Start from **Preset: Skin**, Translucency 0.8, colour orange → Install. In game, an
     animal of that species against a low sun shows orange light through thin parts.
178. **(game)** A mod skin of that species on **Same as species** looks the same; on its own values it differs.
179. **(game)** Look editor on an animal → **Lighting** tab: **This animal** is greyed (its reason shows); on **Whole skin** drag
     Translucency back and forth 20 times. The animals of that skin change as you drag, and the MelonLoader log has no "No free
     animal lighting profile slot". **Save**, restart the game: the look is kept.
180. **(game)** Reset on the Lighting tab puts the saved look back on every animal of the skin.
181. **(game)** The MelonLoader log has one "Lighting slots: N of 15 in use" line after loading.
182. **(game)** A vanilla Triceratops looks as before when no mod sets its lighting.
183. CLI: `tyrant mod lighting <MOD> --species <ID> --translucency 0.5` then `tyrant mod lighting <MOD> --species <ID>` prints the
     block; `--presets` lists the game's presets; the app shows the change after a reload.
184. **(game)** After a lighting **Save**, change Translucency again, then switch scope (or close the window) and choose
     **Discard**: the saved look is back on every animal; leaving the park and coming back still shows the saved look.
185. **(game)** Change iridescence, open the **Lighting** tab and press **Reset**: the iridescence change goes away too, and the
     MelonLoader log's slot count did not go up.
186. **(game)** On a vivarium species: set lighting in the look editor, **Save**, restart the game: it is kept.

## Rig edits on the December 2026 game

187. **(game)** A species or skin whose rig edit turns bones (e.g. a Therizinosaurus with a raised, S-curved neck) looks in the
     Nursery and in the park like the app's model preview: the bends are there, not only the longer bones. The MelonLoader
     log has no "Rig edits are off".

## Sounds on the December 2026 game

188. **(game)** A mod that replaces an animal call (e.g. a species' Social call) plays the new sound in the park, and the
     MelonLoader log says "Replaced event:/… for <species>". The game's own sound is not heard under it.
189. **(game)** A replacement for one species only (**Only <species>**) plays for that species and not for others that share
     the sound; a custom species' own sounds play for it, not for its template.
190. **(game)** Breathing / body sounds replaced for a species play for that species (they come through AnimalAudioComp).
191. **(game)** Other game sounds (humans, vehicles, building, ambience) still play normally with a sound mod installed.

## A data dump that fails

192. **(game, ask first)** With the game data stale and the rest current, Workspace says only the game data is from before the
     update and points to **Run data dump**. Run it: the game opens, closes by itself, and the row turns current.
193. **(game, ask first)** Run the data dump and close the game yourself while it loads: within about 10 s Tyrant shows an
     error that starts with "The game closed before the data dump was written", with the log's reason, and the old data stays.
194. **(ask first)** Quit Steam's launch dialog (or cancel the launch): **Refresh all** ends with a red "Data dump failed: The
     game did not start…" in the log, after the other steps' "done".
195. Close the game, delete `Mods/Tyrant.Dumper.dll` from the game folder and reopen Tyrant: Workspace says Tyrant's files are
     missing or different and offers **Update Tyrant in game**; after it the warning is gone and installed mods are still there.
196. Close the game, move `version.dll` and the `MelonLoader` folder out of the game folder: Workspace shows the same warning, and
     **Update Tyrant in game** brings MelonLoader back (mods stay).
197. **(game, ask first)** Without MelonLoader (`version.dll` moved out), **Run data dump** does not start the game and offers
     **Install dumper**, which brings MelonLoader back.
198. **(game, ask first)** A skin with its own fur mask on a species whose adults have no fur (Acrocanthosaurus) shows that fur, with
     Grow fur off; with Grow fur on, the fur still follows the mask instead of covering the whole body.
199. **(game, ask first)** During **Run data dump** the status line goes from "Waiting for Steam to start the game" through MelonLoader
     and "the game to load its data" to "the data to be written", and the dump arrives as before.
200. **(game, ask first)** **Grow fur** on Diictodon, Diplocaulus or Tiktaalik shows fur, and a healthy animal shows no wounds or
     illness marks. A skin's **Material** page lists no **Rim / fresnel** group unless the mod already sets one.
201. **(game, ask first)** With the game's texture quality lowered and the game restarted, a mod skin looks as soft as a vanilla
     one, with no garbled colours, normals or fur, both cooked and as a loose PNG, and Latest.log says "Mod textures now load at
     1/2 size" (or 1/4). On full quality the skin is as sharp as before.
202. **(game, ask first)** Export a vanilla skin's pattern map and use it unedited in a new skin on that skin: an albino or
     melanistic animal of the new skin has the same colours as one of the vanilla skin. The same with a mod installed by an
     older Tyrant and not reinstalled. Pattern colours in the app's preview match the game's in grey areas.
203. **(game, ask first)** A mod that replaces a vanilla pattern or fur texture with its own unedited export changes nothing.
204. **(game, ask first)** In the Nursery, pick a custom skin with its own pattern map and switch between normal, albino,
     melanistic and leucistic, then drag the pattern and colour sliders: no patch of the body keeps its texture where the
     skin's map is not black, and it looks the same after closing and reopening the Nursery.
205. **(app, ask first)** Mods tab: tick every mod with the top box → **Install to game**: one question, one progress bar, and
     mods that are up to date are skipped. Edit two mods, install again and **Cancel** during the second: the first is
     installed, the second stays ticked. Tick a few and **Remove from game**: a mod that is only in the game is named first.

## Many mods, and MelonLoader 0.7.4 or newer

206. **(game, ask first)** With several mods installed, open the Nursery and look at each mod skin as male, female and baby: every
     one shows its own textures, also skins that use the same image in several places. A skin based on a custom species' starting
     skin still shows that skin where it has no PNG of its own. `Latest.log` has no new warnings from Tyrant.
207. **(game, ask first)** A skin whose babies have fur and whose adults are bare: the baby shows its fur, and when it grows up
     (or the Nursery's age slider goes to adult and back) the fur goes and comes back, with no change of colour or shine
     beyond that. The same with **Grow fur** for babies only, and the other way round (bare baby, furry adult).
208. **(game, ask first)** A custom species' Nursery picture, swatch and Paleopedia picture look as sharp as before.
209. **(game, ask first)** In a park with many modded animals, `Latest.log` has at most a few "Mod textures in use: … MB" lines.
210. **(ask first)** Unzip MelonLoader 0.7.5 into the game folder over 0.7.3: Workspace says Tyrant's files are there twice and
     offers **Update Tyrant in game**; after it `version.dll` is gone, `winhttp.dll` stays, and the game loads the mods.

## Comparing species and skins

211. Use a copy of a park with only vanilla animals. Restart the game for each run. Keep the camera, graphics settings,
     simulation speed and animal count fixed. Compare Tyrant alone, skins on vanilla animals, and the same skins on
     new species with vanilla models. Repeat with custom models and rigs as a separate run.
212. Record time to the main menu and time to load the park separately. In MelonLoader's `Latest.log`, count
     `Added species` lines, check their registration times and record any `species skipped` messages. A skipped
     species does not count toward the test. Keep a copy of the log before restarting.
213. Before opening the Nursery, let the park settle for 60 seconds. Record frame times and graphics memory for
     60 seconds each with simulation paused and running. Then compare equal groups of spawned animals at the
     same distance, first in view and then off camera. Repeat the same sequence on the previous build.
214. For authored Unity prefabs, the normal run should have no `Species render state` lines. For a separate diagnostic
     run, launch the game with `TYRANT_SPECIES_DIAGNOSTICS=1` to log renderer changes. Leave it unset for timing runs.
215. **(game, ask first)** Animals with a custom model (InGen Rex, Ultimasaurus) look as before near and far, as baby and adult:
     no holes, no faces turned inside out, no change when a lower detail level takes over.
216. **(game, ask first)** With a texture mod for a fence or building, place that object in a large park: it shows the mod's texture
     within 10 seconds (it was 2; the search for new objects runs less often when it takes long).
217. **(game, ask first)** An animal with a rig edit keeps its edited pose through a mutation change, a skin change and back, and growing up.
218. MelonLoader started from `winhttp.dll` or a renamed DLL, with another tool's `version.dll` beside it: Workspace installs and
     updates Tyrant as usual and leaves that `version.dll` alone.
219. Workspace → Tyrant in the game: tick **Write a performance report to the game's log**; **Show log file** appears and opens
     Explorer at `Latest.log`. Untick it: the button goes. Without Tyrant in the game the switch is not shown.
220. **(game, ask first)** With it ticked, start the game: `Latest.log` says "Performance report is on". Load a park and play for
     two minutes: a report of at least five lines comes each minute, with believable FPS, graphics memory and animal counts, and no "unknown".
     None comes in the main menu, while loading or while another window is in front.
221. **(game, ask first)** With it unticked and the game restarted, `Latest.log` has no performance lines.
222. **(game, ask first)** Give one animal its own look in the in-game editor, save the park, leave to the main menu and load the park:
     the animal still has its look, `Latest.log` says "1 single-animal look(s) for save", and `UserData/Tyrant/Looks` has the save's file.
223. **(game, ask first)** With a mod that replaces a sound for one species only: that species plays it, others keep theirs, and
     `Latest.log` has no `AccessTools.Field: Could not find field` line about `isPlaying` or `uniqueID`.
224. **(game, ask first)** With the performance report on, a park with many animals whose rig edits move `HeadIK` or other small bones: the
     report's rig edits time is lower than with 0.2.6-beta, and the animals look the same, also right after placing them and when grown.
225. **(game, ask first)** A mod whose skin moves many bones (e.g. New Concavenator, 43 bones): it looks the same as with 0.2.6-beta, and the
     performance report's rig edits time is much lower. `Latest.log` has no "Rig edits use the slower way" line.
226. **(game, ask first)** With a species whose rig edit moves its neck: `Latest.log` says "head look re-aimed for its rig edit" for it, never
     "could not be re-aimed", and the animal's head looks at things straight, not off to one side or down.
227. **(game, ask first)** With the performance report on and animals of several mods with rig edits in the park: each report ends with
     "Rig edits: … animals with … edited bones" and a line per mod, the costliest first; their times add up to about the "rig edits"
     time in "Tyrant's own code". In a park without such animals those lines are missing.
228. Open a mod whose model has flat-shaded parts (e.g. New Concavenator's quills) and click **Check**: the model's page then shows a LOD 1 with
     about the game's share of the vertices, and its preview under **LOD 1** has a whole body, not a few large triangles.
229. **(game, ask first)** The same animal in the game: walk the camera away from it slowly. The body keeps its shape when the model changes to
     LOD 1, and the quills do not visibly jump.
230. A mod with old models in `models\` (a mod made before 0.2.2 whose model was replaced): **Mod details** says how many and how large;
     **Move them to the Recycle Bin** takes them away, the line goes, and the mod's models still show in 3D. They are in the Windows Recycle Bin.
231. **(game, ask first)** With the performance report on, a big park with rig-edited animals of several mods: the report's rig edits time is a
     few times lower than with 0.2.6-beta. Look at the animals near and far, walking, eating and sleeping: necks, heads and tails sit as before,
     and nothing jitters or drifts. `Latest.log` has no "Rig edits failed", "slower way" or "bone tree" line.
232. **(game, ask first)** With such animals in the park: place new ones, sell some, change skins, also while the game is paused, let a baby grow
     up, open and close the Nursery, then load another park. The edits stay on the right animals and the game does not crash.
233. **(game, ask first)** With the performance report on: the "Per frame" line ends with the game's frame limit as set in its settings (vertical
     sync with the screen's rate, a number, or none), and with vertical sync on in a small park the main thread's waiting time is large.
234. In a beta (a version like `0.3.0-beta`), click **Update add-on** on the Blender card: the "is older" line goes away and **Open in Blender** works.
235. Update from a beta to its release with Tyrant in the game: the release asks once to update Tyrant in game, also when the framework number is the same.
