<script lang="ts">
  import BehaviourCard from './BehaviourCard.svelte';
  import BreedingCard from './BreedingCard.svelte';
  import DietCard from './DietCard.svelte';
  import HabitatCard from './HabitatCard.svelte';
  import PortraitsCard from './PortraitsCard.svelte';
  import RemoveSpeciesDialog from './RemoveSpeciesDialog.svelte';
  import StartingSkinChoice, { freshChoice, startParams, startingSkinOf, type StartingChoice } from './StartingSkinChoice.svelte';
  import { onMount, untrack } from 'svelte';
  import { getSession } from '$lib/stores/session.svelte';
  import { getTab } from '$lib/shell/tab.svelte';
  import type { ModAnimalDto, ModAnimalDatabase, ModSpeciesBehaviourDto, ModSpeciesTemplateDto, SpeciesRemoval, SpeciesSkinsRow, TemplatePictureKind } from '$lib/rpc/types.gen';
  import OpenInBlender from '$lib/blender/OpenInBlender.svelte';
  import RecordTree from './RecordTree.svelte';
  import SizeCard from './SizeCard.svelte';
  import SkinOrderList from './SkinOrderList.svelte';
  import SocialCard from './SocialCard.svelte';
  import SpeciesSoundsCard from './SpeciesSoundsCard.svelte';
  import Thumb from './Thumb.svelte';
  import { huntsPrey } from './speciesIdentity';
  import type { AddedSound } from '$lib/sounds/audio';
  import type { ModDoc } from './modDoc.svelte';

  let { doc, onPrefab = () => {}, onAddSkin = () => {}, onOpenSkin = () => {}, onAddSound = () => {}, onOpenSound = () => {} }: {
    doc: ModDoc; onPrefab?: (target: string) => void; onAddSkin?: (species: string) => void; onOpenSkin?: (id: string) => void;
    /** The species page's Sounds: + Add (the sound picker on this species) and Edit (a replacement's own page). */
    onAddSound?: (species: string) => void; onOpenSound?: (sound: AddedSound) => void;
  } = $props();
  const session = getSession();
  const tab = getTab();
  let database = $state.raw<ModAnimalDatabase | null>(null);
  let templates = $state<SpeciesSkinsRow[]>([]);
  let selected = $state('');
  let speciesId = $state('');
  let template = $state('');
  let name = $state('');
  let genus = $state('');
  let epithet = $state('');
  /** The new species' starting skin (create form), and the one being made for a species without one (Skins section). */
  let choice = $state<StartingChoice>(freshChoice(''));
  let making = $state<StartingChoice | null>(null);
  let cost = $state<number | undefined>(undefined);
  let values = $state<Record<string, number | undefined>>({});
  let dataValues = $state<Record<string, string>>({});
  let localization = $state<Record<string, string>>({});
  let textLanguage = $state('en-US');
  /** Each language's Paleopedia texts as edited (language code → field → text); an empty translation uses the English text in game. */
  let texts = $state<Record<string, Record<string, string>>>({});
  let previous: ModAnimalDto | undefined;
  let saving = false;
  let lastRevision: string | undefined;
  /** The Behaviour card's choice (the profile it starts from and its rules): the stored one, or null for the template's, until changed there. */
  let behaviour = $state<ModSpeciesBehaviourDto | null>(null);
  /** Counts the reloads below: the identity cards start again from the reloaded values each time. */
  let loads = $state(0);
  let busy = $state(false);
  let failed = $state(false);
  let initialized = false;
  let generation = 0;
  const animal = $derived(database?.animals.find((a) => a.id === selected));
  const creating = $derived(!selected);
  const templateSkins = $derived(templates.find((t) => t.speciesId === (creating ? template : animal?.base))?.skins ?? []);

  onMount(async () => {
    const result = await tab.safely(() => session.rpc.call('mods.species'));
    templates = result?.species.filter((s) => !s.vivarium && s.skins.length > 0) ?? [];
    if (!template) template = templates[0]?.speciesId ?? '';
  });

  $effect(() => {
    const revision = doc.detail?.revision;
    if (!saving && revision && revision !== lastRevision) void reload();
  });

  async function reload() {
    lastRevision = doc.detail?.revision;
    const current = ++generation;
    const result = await tab.safely(() => session.rpc.call('mods.animalDatabase', { id: doc.id }));
    if (current !== generation) return;
    failed = !result;
    if (!result) return;
    database = result;
    if (!initialized) { selected = result.animals[0]?.id ?? ''; initialized = true; }
    if (selected && !result.animals.some((a) => a.id === selected)) selected = '';
  }

  // A sibling card can save independently. Only carry local differences across a refresh
  // of the same animal. Untouched values still follow undo and external database edits.
  function merge<T>(old: Record<string, T>, local: Record<string, T>, incoming: Record<string, T>) {
    const result = { ...incoming };
    for (const key of new Set([...Object.keys(old), ...Object.keys(local)])) {
      if (local[key] === old[key]) continue;
      if (key in local) result[key] = local[key];
      else delete result[key];
    }
    return result;
  }

  const changedFields = $derived.by(() => {
    const changes: Record<string, string> = {};
    for (const f of animal?.dataFields ?? [])
      if (f.editable && dataValues[f.path] !== f.value) changes[f.path] = dataValues[f.path];
    return changes;
  });
  const different = (a: unknown, b: unknown) => JSON.stringify(a) !== JSON.stringify(b);
  const dirty = $derived(!!database && (
    speciesId !== (animal?.id ?? '') || name !== (animal?.name ?? '') || genus !== (animal?.genus ?? '')
    || epithet !== (animal?.epithet ?? '') || (cost ?? null) !== (animal?.cost ?? null)
    || different(values, animal?.stats ?? {}) || different(localization, animal?.localization ?? {})
    || different(behaviour, animal?.behaviour ?? null) || !!changedTexts() || Object.keys(changedFields).length > 0
    || (creating && different(choice, freshChoice(template)))
  ));

  export function canLeave(): boolean | Promise<boolean> {
    if (busy) return false;
    return !dirty || session.platform.confirm('Discard unsaved species changes?', 'Discard changes');
  }
  onMount(() => {
    tab.canClose = canLeave;
    return () => { if (tab.canClose === canLeave) tab.canClose = undefined; };
  });

  function selectAnimal(id: string) {
    if (selected === id) return;
    const allowed = canLeave();
    if (allowed === true) selected = id;
    else if (allowed) void allowed.then(ok => { if (ok) selected = id; });
  }

  $effect(() => {
    const source = animal;
    // Saving can return the same record instance. Reconcile it even then.
    if (source) void database;
    untrack(() => {
      const old = source && previous?.id === source.id ? previous : undefined;
      previous = source;
      speciesId = source?.id ?? '';
      if (!old || name === old.name) name = source?.name ?? '';
      if (!old || genus === old.genus) genus = source?.genus ?? '';
      if (!old || epithet === old.epithet) epithet = source?.epithet ?? '';
      if (!old || (cost ?? null) === old.cost) cost = source?.cost ?? undefined;
      values = old ? merge(old.stats, values, source!.stats) : { ...source?.stats };
      localization = old ? merge(old.localization, localization, source!.localization) : { ...source?.localization };
      if (!old || !different(behaviour, old.behaviour ?? null)) behaviour = source?.behaviour ?? null;
      const incoming = Object.fromEntries((source?.dataFields ?? []).filter(f => f.editable).map(f => [f.path, f.value]));
      if (old) for (const f of old.dataFields) {
        if (f.editable && f.path in incoming && dataValues[f.path] !== f.value) incoming[f.path] = dataValues[f.path];
      }
      dataValues = incoming;
      const server = source?.texts ?? {};
      texts = Object.fromEntries([...new Set([...Object.keys(server), ...Object.keys(old ? texts : {})])].map(code =>
        [code, old ? merge(old.texts?.[code] ?? {}, texts[code] ?? {}, server[code] ?? {}) : { ...server[code] }]));
      loads++;
      if (source) template = source.base;
    });
  });

  // A different template has different skins, so the starting skin goes back to copying its first.
  $effect(() => {
    choice = freshChoice(template);
  });
  // Another animal: no half-made starting skin carries over.
  $effect(() => {
    void selected;
    making = null;
  });

  // A new species shows what it inherits from the chosen template, as an existing species does from its own.
  let templateStats = $state<ModSpeciesTemplateDto | null>(null);
  $effect(() => {
    const chosen = creating ? template : '';
    if (!chosen) {
      templateStats = null;
      return;
    }
    void tab.quietly(() => session.rpc.call('mods.speciesTemplate', { template: chosen })).then((r) => {
      if (creating && chosen === template) templateStats = r?.found ? r : null;
    });
  });
  const inheritedCost = $derived(creating ? (templateStats?.cost ?? null) : (animal?.inheritedCost ?? null));
  const inheritedStats = $derived<Record<string, number>>(creating ? (templateStats?.stats ?? {}) : (animal?.inheritedStats ?? {}));

  const validId = $derived(/^[a-z0-9](?:[a-z0-9-]{1,62})[a-z0-9]$/.test(speciesId));
  let socialValid = $state(true);
  let dietValid = $state(true);
  let breedingValid = $state(true);
  /** The game shows the species' own social info text instead of its group sentence: English text here, or one the template has. */
  const ownSocialInfo = $derived(!!texts['en-US']?.socialInfo?.trim()
    || !['', 'null'].includes(animal?.dataFields?.find((f) => f.path === '/paleopediaSocialInfo')?.value ?? ''));
  const canSave = $derived((creating || (socialValid && dietValid && breedingValid)) && !!name.trim() && !!genus.trim() && !!epithet.trim() && (!creating || (validId && !!template && !(choice.kind === 'png' && !choice.male))));
  /** This mod's starting skin of the shown species, when it has one. */
  const startingSkin = $derived(animal?.startingSkinId ? doc.detail?.skins.find((s) => s.id === animal.startingSkinId) : undefined);
  /** This mod's skins of the shown species. */
  const speciesSkins = $derived((doc.detail?.skins ?? []).filter((s) => s.species === animal?.key));
  /** Their Nursery skin picker order, which only a species with its own starting skin can set. */
  const skinOrder = $derived(startingSkin && animal ? (doc.detail?.skinOrders?.[animal.key] ?? null) : null);

  /** The record rows of the profile's rule list, which a chosen behaviour builds itself (SpeciesBehaviours.IsRuleField in the game). */
  const RULES_PATH = '/brain/combat/shared/combatProfile/aggressionProfileEntries';
  const isRuleField = (path: string) => path === RULES_PATH || path.startsWith(RULES_PATH + '/');
  /** The rules of the template's own profile, when the data dump lists it. */
  const templateRules = $derived(database?.profiles?.find((p) => p.asset === animal?.templateProfile)?.rules ?? null);
  /** Whether `chosen` is a behaviour of its own rather than the template's profile and rules (rule order aside). */
  function ownBehaviour(chosen: ModSpeciesBehaviourDto | null) {
    if (!chosen) return false;
    if (!templateRules) return true;
    const ticked = new Set(chosen.rules);
    const template = new Set(templateRules);
    return chosen.startFrom !== animal?.templateProfile || ticked.size !== template.size || [...ticked].some((r) => !template.has(r));
  }
  /** The behaviour a save sends: the card's, once it has a profile to start from. */
  const sending = $derived(behaviour?.startFrom ? behaviour : null);
  const customBehaviour = $derived(ownBehaviour(sending ?? animal?.behaviour ?? null));
  /** Whether the species hunts: its ticked rules, else the template's (unknown without a data dump, so no warning). */
  const hasPredation = $derived.by(() => {
    const ticked = behaviour?.rules ?? templateRules;
    return ticked ? huntsPrey(ticked) : true;
  });
  const ruleRowsEdited = () => (animal?.dataFields ?? []).some((f) => f.editable && isRuleField(f.path) && (dataValues[f.path] ?? f.value) !== f.templateValue);

  const languages: [string, string][] = [['en-US', 'English'], ['fr', 'French'], ['es', 'Spanish'], ['pt', 'Portuguese'], ['de', 'German'], ['ru', 'Russian'], ['zh-CN', 'Chinese']];
  const textFields: [string, string][] = [['description', 'Description'], ['characterNotes', 'Character notes'], ['socialInfo', 'Social info']];
  const translated = (code: string) => Object.values(texts[code] ?? {}).some((text) => text.trim() !== '');
  /** The texts that differ from the files, without the English name (that is the Display name). */
  function changedTexts(): Record<string, Record<string, string>> | null {
    const changed: Record<string, Record<string, string>> = {};
    for (const [code, slots] of Object.entries(texts))
      for (const [slot, text] of Object.entries(slots))
        if (!(code === 'en-US' && slot === 'name') && text !== (animal?.texts?.[code]?.[slot] ?? '')) (changed[code] ??= {})[slot] = text;
    return Object.keys(changed).length ? changed : null;
  }
  function setText(code: string, slot: string, text: string) {
    texts[code] = { ...(texts[code] ?? {}), [slot]: text };
  }
  /** Stats, cost and record back to the template's, and its behaviour too when the data dump lists it (the cards start again). */
  function resetToTemplate() {
    values = {};
    cost = undefined;
    dataValues = Object.fromEntries((animal?.dataFields ?? []).filter(f => f.editable).map(f => [f.path, f.templateValue]));
    if (templateRules && animal?.templateProfile) behaviour = { startFrom: animal.templateProfile, rules: [...templateRules] };
    loads++;
  }

  async function save(updateDatabase = false) {
    if (updateDatabase && !(await session.platform.confirm(
      'Save this species using the latest dumped template? Only edits with matching field paths and types carry over. Obsolete habitat stats and unmatched edits will be discarded. Back up animals.db first and review Habitat afterwards.',
      'Update database'))) return;
    const sent = creating ? null : sending;
    if (sent && ownBehaviour(sent) && ruleRowsEdited()
      && !(await session.platform.confirm("Saving this behaviour drops your edits to the profile's rules in the full animal record. Save anyway?", 'Save species'))) return;
    busy = saving = true;
    ++generation;
    try {
      const stats = Object.fromEntries(Object.entries(values).filter((entry): entry is [string, number] => entry[1] !== undefined));
      const fields = { speciesId, name, genus, epithet, cost: cost ?? null, stats, dataFields: changedFields, localization };
      const added = creating;
      const start = { startingSkin: startingSkinOf(choice, template), ...startParams(choice) };
      if (await doc.edit(added ? 'mods.addSpecies' : 'mods.setSpecies', added ? { ...fields, template, ...start } : { ...fields, texts: changedTexts(), behaviour: sent, ...(updateDatabase ? { updateDatabase: true } : {}) }, { undoable: false })) {
        previous = undefined;
        selected = speciesId;
        await reload();
        tab.info(added ? `Added species '${name}'.` : `Saved '${name}' and its stats.`);
      }
    } finally {
      busy = saving = false;
      if (doc.detail?.revision !== lastRevision) void reload();
    }
  }
  async function makeStartingSkin() {
    if (!making || !animal) return;
    if (await doc.edit('mods.addStartingSkin', { speciesId: selected, ...startParams(making) }, { undoable: false })) making = null;
  }
  function setStart(skin: number, skinName: string | null) {
    void doc.edit('mods.setSpeciesStartingSkin', { speciesId: selected, startingSkin: skin, name: skinName }, { undoable: false });
  }
  async function pickSwatch() {
    const png = await session.platform.openFile('Choose a swatch PNG for the starting skin', ['png']);
    if (png) await doc.edit('mods.setSpeciesSwatch', { speciesId: selected, png }, { undoable: false });
  }
  /** What deleting the shown species takes with it (mods.speciesRemoval), while its dialog is open. */
  let removal = $state<SpeciesRemoval | null>(null);
  async function askDelete() {
    removal = await tab.safely(() => session.rpc.call('mods.speciesRemoval', { id: doc.id, speciesId: selected })) ?? null;
  }
  async function deleteSpecies(deleteFiles: boolean) {
    const gone = selected;
    removal = null;
    if (await doc.edit('mods.removeSpecies', { speciesId: gone, deleteFiles }, { undoable: false })) {
      selected = database?.animals.find((a) => a.id !== gone)?.id ?? '';
      tab.info(`Deleted species '${gone}'.`);
    }
  }
  async function makeDefault(skin: string, name: string) {
    const current = startingSkin?.name;
    const message = `Make ${name} the starting skin of ${animal?.name}? It becomes the look the species starts with (skin 0).`
      + (current ? ` ${current} stays as an ordinary skin; what ${name} took from it (PNGs, colours, portraits, swatch) is copied into ${name} first.`
        + ` ${name} takes ${current}'s place in the skin picker, and ${current} takes ${name}'s.` : '')
      + ` Skins based on 0 take what they have no PNG for from ${name}, and animals with skin 0 in saved parks will wear it.`;
    if (!(await session.platform.confirm(message, 'Make default'))) return;
    await doc.edit('mods.makeStartingSkin', { skin });
  }
  async function pickIcon() {
    const png = await session.platform.openFile('Choose a Nursery picture PNG (512×256)', ['png']);
    if (png) await doc.edit('mods.setSpeciesIcon', { speciesId: selected, png }, { undoable: false });
  }
  async function pickPaleopediaPicture() {
    const png = await session.platform.openFile('Choose a Paleopedia picture PNG (16:9; the game uses 2048×1152)', ['png']);
    if (png) await doc.edit('mods.setSpeciesPaleopediaPicture', { speciesId: selected, png }, { undoable: false });
  }
  /** Saves the template's own picture as a PNG where the user chooses (never into the mod): the game's, to design over. */
  async function saveTemplatePicture(kind: TemplatePictureKind) {
    const species = animal?.base;
    if (!species) return;
    const label = kind === 'nursery' ? 'Nursery picture' : 'Paleopedia picture';
    const path = await session.platform.saveFile(`Save ${species}'s ${label} (the game's, for reference)`, `${species} ${kind} picture.png`, 'png');
    if (!path) return;
    const saved = await tab.safely(() => session.rpc.call('species.saveTemplatePicture', { species, kind, path }));
    if (saved) tab.info(`Saved ${saved.species}'s ${label} (${saved.width}×${saved.height}) to ${saved.path}.`);
  }
</script>

<section class="database" aria-label="Species database">
  <h2>Species database</h2>
  <div><button disabled={!database?.animals.length} onclick={() => doc.detail && session.platform.reveal(`${doc.detail.dir}/animals.db`)}>Show database file</button></div>
  <p class="hint">Animals live in a separate SQLite file, animals.db. Edit it with SQL or a database editor, then return to this tab to reload.</p>
  <p class="hint">Each animal gets its own Nursery entry. Creation copies its template's serialized animal and linked asset fields. Blank basic stats inherit the template; the full record below includes AI, growth, social, combat, and other settings.</p>
  <p class="warn">Experimental: spawning and save/reload still need an in-game test. Keep the mod installed when loading parks containing its animals.</p>
  {#if failed}
    <p>Could not load the species database. <button onclick={reload}>Try again</button></p>
  {:else if database}
    <div class="toolbar">
      <label>Animal
        <select value={selected} disabled={busy} onchange={(e) => {
          const id = e.currentTarget.value;
          e.currentTarget.value = selected;
          selectAnimal(id);
        }}>
          <option value="">New species…</option>
          {#each database.animals as entry (entry.id)}<option value={entry.id}>{entry.name}</option>{/each}
        </select>
      </label>
      <button onclick={() => selectAnimal('')} disabled={busy}>Add species</button>
      <span role="status">{busy ? 'Saving...' : dirty ? 'Unsaved changes' : creating ? 'New species' : 'Saved'}</span>
    </div>
    <form onsubmit={(event) => { event.preventDefault(); void save(); }}>
      <fieldset disabled={busy}>
        <legend>{creating ? 'New animal' : animal?.name}</legend>
        <div class="grid">
          <label>Species id <input bind:value={speciesId} readonly={!creating} placeholder="my-new-animal" required /></label>
          {#if creating}
            <label>Template
              <select bind:value={template} required>
                {#each templates as source}<option value={source.speciesId}>{source.speciesId}</option>{/each}
              </select>
            </label>
          {:else}<p class="hint">Template: {animal?.base}</p>{/if}
          <label>Display name <input bind:value={name} required /></label>
          <label>Genus <input bind:value={genus} required /></label>
          <label>Species epithet <input bind:value={epithet} required /></label>
          <label>Purchase cost
            <input type="number" min="0" max="2147483647" step="1" bind:value={cost} placeholder={inheritedCost?.toString() ?? 'Template value'} />
            {#if inheritedCost != null}<span class="hint">Template: {inheritedCost}</span>{/if}
          </label>
        </div>
        {#if creating && template}
          <StartingSkinChoice {templates} {template} speciesName={name} value={choice} onChange={(c) => (choice = c)} />
          <p class="hint">The starting skin becomes a skin in this mod: its PNGs, colours, model and portraits are yours to edit on its page.</p>
        {/if}
        {#if animal && !creating}
          <button type="button" disabled={!canSave} onclick={() => save(true)}>Update database</button>
          <p class="hint">After a PK update, refresh the game data dump first. Updating replaces this record with the new template and reapplies compatible edits.</p>
        {/if}
        <h3>Animal stats</h3>
        <div class="grid">
          {#each database.fields as field (field.id)}
            <label>{field.label} <span class="unit">({field.unit})</span>
              <input type="number" min={field.min} max={field.max} step="any" bind:value={values[field.id]}
                placeholder={inheritedStats[field.id]?.toString() ?? 'Template value'} />
              {#if inheritedStats[field.id] != null}<span class="hint">Template: {inheritedStats[field.id]}</span>{/if}
            </label>
          {/each}
        </div>
        {#if !creating}
          <SocialCard fields={animal?.dataFields ?? []} bind:values={dataValues} bind:valid={socialValid} {ownSocialInfo} />
          {#key loads}
            <DietCard fields={animal?.dataFields ?? []} bind:values={dataValues} bind:valid={dietValid} {hasPredation} />
            <BehaviourCard fields={animal?.dataFields ?? []} bind:values={dataValues} profiles={database.profiles ?? []} rules={database.rules ?? []}
              templateProfile={animal?.templateProfile ?? null} bind:behaviour confirm={(message) => session.platform.confirm(message, 'Start from')} />
            <HabitatCard fields={animal?.dataFields ?? []} bind:values={dataValues} />
            <BreedingCard fields={animal?.dataFields ?? []} bind:values={dataValues} bind:valid={breedingValid} />
          {/key}
          <section class="texts" aria-label="Paleopedia text">
            <h3>Paleopedia text</h3>
            <p class="hint">What the species' Paleopedia page says. Every language without its own text uses the English, so write English first and translate later.</p>
            <label class="language">Language
              <select bind:value={textLanguage}>
                {#each languages as [code, label] (code)}<option value={code}>{code === 'en-US' ? label : `${label} (${translated(code) ? 'translated' : 'uses English'})`}</option>{/each}
              </select>
            </label>
            {#if textLanguage === 'en-US'}
              <p class="hint">The English name is the Display name above. Empty character notes or social info show the template's.</p>
            {:else}
              <div class="text-field">
                <label>Name <input value={texts[textLanguage]?.name ?? ''} placeholder={name} oninput={(e) => setText(textLanguage, 'name', e.currentTarget.value)} /></label>
                {@render fallback('name', 'Name')}
              </div>
            {/if}
            {#each textFields as [slot, label] (slot)}
              <div class="text-field">
                <label>{label}
                  <textarea rows={slot === 'description' ? 6 : 3} value={texts[textLanguage]?.[slot] ?? ''}
                    placeholder={textLanguage === 'en-US' ? '' : (texts['en-US']?.[slot] ?? '')}
                    oninput={(e) => setText(textLanguage, slot, e.currentTarget.value)}></textarea>
                </label>
                {#if textLanguage !== 'en-US'}{@render fallback(slot, label)}{/if}
              </div>
            {/each}
          </section>
          {#snippet fallback(slot: string, label: string)}
            {#if (texts[textLanguage]?.[slot] ?? '').trim() === ''}<span class="hint">Uses English</span>
            {:else}<span><button type="button" class="small" aria-label="{label}: Use English" onclick={() => setText(textLanguage, slot, '')}>Use English</button></span>{/if}
          {/snippet}
          <details class="advanced">
            <summary><h3>Text files</h3> <span class="hint">Advanced: where each text is stored.</span></summary>
            <p class="hint">Each key points to its own plain text file. For example, mirabilis/description reads localization/en-US/mirabilis/description.txt. The Show buttons open the file of the language picked above.</p>
            <div class="grid">
              {#each ['name', 'description', 'characterNotes', 'socialInfo'] as slot}
                <label>{slot} key <input bind:value={localization[slot]} placeholder={`mirabilis/${slot}`} /></label>
                <button type="button" disabled={!localization[slot]} onclick={() => doc.detail && session.platform.reveal(`${doc.detail.dir}/localization/${textLanguage}/${localization[slot].replaceAll('\\', '/')}.txt`)}>Show {slot} text file</button>
              {/each}
            </div>
          </details>
          <details class="advanced">
            <summary><h3>Full animal record</h3> <span class="hint">Advanced: every field the game stores for this animal. Most species never need it.</span></summary>
            <p class="hint">Stored in animal_fields. Edit numbers, booleans, enum names and text here or with SQL. Paths follow the game's fields; reference and structural rows describe inherited assets and arrays. Purchase cost is in animal_species; the basic stats above are in animal_stats.</p>
            <RecordTree fields={animal?.dataFields ?? []} bind:values={dataValues} hidden={customBehaviour ? isRuleField : undefined} hiddenNote="Rules are set on the Behaviour card." />
          </details>
        {/if}
        <div class="actions">
          <button type="submit" class="primary" disabled={!canSave}>{busy ? 'Saving…' : creating ? 'Create species' : 'Save species'}</button>
          <button type="button" onclick={resetToTemplate}>Reset stats to template</button>
        </div>
      </fieldset>
    </form>
    {#if animal && !creating}
      <h3>Prefab and look</h3>
      <div class="toolbar">
        <button type="button" onclick={() => onPrefab(animal.key)}>Prefab settings</button>
        <OpenInBlender species={animal.key} mod={doc.id} />
        {#if animal.prefab}
          <button type="button" onclick={() => doc.edit('mods.setSpeciesPrefab', { speciesId: selected, bundle: null, asset: null }, { undoable: false })}>Use template prefab</button>
          <span class="hint">This species loads a Unity bundle ({animal.prefab.bundle}); the Unity path is parked.</span>
        {/if}
      </div>
      <h3>Size</h3>
      <SizeCard {doc} target={animal.key} />
      <SpeciesSoundsCard {doc} species={animal.key} onOpen={onOpenSound} onAdd={() => onAddSound(animal.key)} />
      <h3>Nursery picture</h3>
      <p class="hint">The picture on its Nursery card and the Nursery's species panel. {animal.icon ? `Using ${animal.icon}.` : "Using the template's picture."} The game's are 512×256 PNGs.</p>
      {#if animal.icon}<Thumb modId={doc.id} file={animal.icon} size={256} aspect={2} label="Nursery picture of {animal.name}" version="{doc.detail?.revision}|{doc.detail?.filesStamp}" />{/if}
      <div class="toolbar">
        <button type="button" aria-label="Nursery picture: Choose PNG…" onclick={pickIcon}>Choose PNG…</button>
        <button type="button" aria-label="Nursery picture: Use template picture" disabled={!animal.icon} onclick={() => doc.edit('mods.setSpeciesIcon', { speciesId: selected, png: null }, { undoable: false })}>Use template picture</button>
        <button type="button" aria-label="Nursery picture: Save template picture…" onclick={() => saveTemplatePicture('nursery')}>Save template picture…</button>
      </div>
      <p class="hint">Save template picture… saves {animal.base}'s own as a PNG. Nursery pictures have a transparent background. These are the game's pictures, for designing yours over: don't share them or put them in the mod.</p>
      <h3>Paleopedia picture</h3>
      <p class="hint">The big picture on the species' own Paleopedia page (also its row in the Paleopedia's animal list, and its notifications). {animal.paleopediaPicture ? `Using ${animal.paleopediaPicture}.` : "Using the template's picture."} The game's are 2048×1152 (16:9) PNGs.</p>
      {#if animal.paleopediaPicture}<Thumb modId={doc.id} file={animal.paleopediaPicture} size={256} aspect={16 / 9} label="Paleopedia picture of {animal.name}" version="{doc.detail?.revision}|{doc.detail?.filesStamp}" />{/if}
      <div class="toolbar">
        <button type="button" aria-label="Paleopedia picture: Choose PNG…" onclick={pickPaleopediaPicture}>Choose PNG…</button>
        <button type="button" aria-label="Paleopedia picture: Use template picture" disabled={!animal.paleopediaPicture} onclick={() => doc.edit('mods.setSpeciesPaleopediaPicture', { speciesId: selected, png: null }, { undoable: false })}>Use template picture</button>
        <button type="button" aria-label="Paleopedia picture: Save template picture…" onclick={() => saveTemplatePicture('paleopedia')}>Save template picture…</button>
      </div>
      <p class="hint">Save template picture… saves {animal.base}'s own as a PNG. Paleopedia pictures are full 16:9 scenes. These are the game's pictures, for designing yours over: don't share them or put them in the mod.</p>
    {/if}
    {#if animal && !creating}
      <section class="skins" aria-label="Skins">
        <h3>Skins</h3>
        {#if templateSkins.length > 0 && !templateSkins.some((s) => s.index === (animal.startingSkin ?? 0))}
          <p class="error" role="alert">{animal.base} has no skin number {animal.startingSkin}, so the game would skip this species. Pick one of its skins below. (A data dump made by an older Tyrant could list mods' skins as the game's.)</p>
        {/if}
        {#if startingSkin}
          <p class="hint">The species starts with its own skin; edit its PNGs, name, swatch and portraits on its page. Add more skins below; other mods can add skins to it too.</p>
          <div class="toolbar">
            <span>Starting skin: {startingSkin.name}</span>
            <button type="button" aria-label="Open starting skin" onclick={() => onOpenSkin(startingSkin.id)}>Open</button>
          </div>
          <div class="grid">
            <label>Template skin
              <select value={animal.startingSkin ?? 0} onchange={(e) => setStart(Number(e.currentTarget.value), animal.startingSkinName ?? null)}>
                {#each templateSkins as s (s.index)}<option value={s.index}>{s.name}</option>{/each}
              </select>
            </label>
          </div>
          <p class="hint">The {animal.base} skin the game copies to make this species' starting skin. Maps without a PNG of their own come from it.</p>
        {:else}
        <p class="hint">The species starts with one skin copied from {animal.base}. Add more skins below; other mods can add skins to it too.</p>
        <div class="grid">
          <label>Starting skin
            <select value={animal.startingSkin ?? 0} onchange={(e) => setStart(Number(e.currentTarget.value), animal.startingSkinName ?? null)}>
              {#each templateSkins as s (s.index)}<option value={s.index}>{s.name}</option>{/each}
            </select>
          </label>
          <label>Starting skin name
            <input value={animal.startingSkinName ?? ''} placeholder={templateSkins.find((s) => s.index === (animal.startingSkin ?? 0))?.name ?? ''}
              onchange={(e) => setStart(animal.startingSkin ?? 0, e.currentTarget.value.trim() || null)} />
          </label>
        </div>
        <div class="toolbar">
          <button type="button" onclick={pickSwatch}>Choose swatch PNG…</button>
          <button type="button" disabled={!animal.swatch} onclick={() => doc.edit('mods.setSpeciesSwatch', { speciesId: selected, png: null }, { undoable: false })}>Use template swatch</button>
        </div>
        <PortraitsCard {doc} target={{ speciesId: selected, speciesKey: animal.key }} />
        {#if making}
          <StartingSkinChoice {templates} template={animal.base} speciesName={animal.name} value={making} onChange={(c) => (making = c)} />
          <div class="toolbar">
            <button type="button" class="primary" disabled={making.kind === 'png' && !making.male} onclick={makeStartingSkin}>Create starting skin</button>
            <button type="button" onclick={() => (making = null)}>Cancel</button>
          </div>
        {:else}
          <div><button type="button" onclick={() => (making = freshChoice(animal.base, animal.startingSkin ?? 0))}>Make an editable starting skin</button></div>
        {/if}
        {/if}
        {#if skinOrder}
          <p class="hint">Drag skins to set their order in the Nursery skin picker.</p>
          {#key animal.key}
            <SkinOrderList {doc} speciesKey={animal.key} order={skinOrder} skins={speciesSkins} {onOpenSkin} onMakeDefault={makeDefault} />
          {/key}
        {:else}
          {#if !startingSkin}<p class="hint">Setting the skin picker order needs an editable starting skin.</p>{/if}
          <ul class="skin-list">
            {#each speciesSkins as s (s.id)}
              <li><button type="button" onclick={() => onOpenSkin(s.id)}>{s.name}</button>{#if s.starting}<span class="hint"> · starting skin</span>{:else}
                <button type="button" class="small" aria-label="Make {s.name} the default" title="Make it the species' starting (default) skin" onclick={() => makeDefault(s.id, s.name)}>Make default</button>{/if}{#if s.group}<span class="hint"> · {s.group}</span>{/if}</li>
            {/each}
          </ul>
        {/if}
        <div><button type="button" onclick={() => onAddSkin(animal.key)}>Add skin</button></div>
      </section>
      <section class="danger" aria-label="Delete species">
        <h3>Delete species</h3>
        <p class="hint">Removes {animal.name} from this mod with its skins, models, sounds and prefab settings.</p>
        <div><button type="button" disabled={busy} onclick={askDelete}>Delete species…</button></div>
      </section>
    {/if}
    {#if removal}
      <RemoveSpeciesDialog plan={removal} onConfirm={deleteSpecies} onCancel={() => (removal = null)} />
    {/if}
    {#if creating && !templates.length}<p class="hint">Run the game's data dump on the Workspace tab to choose a template.</p>{/if}
  {:else}<p class="hint">Loading species…</p>{/if}
</section>

<style>
  .database { max-width: 900px; display: grid; gap: 12px; }
  h2, p { margin: 0; }
  .toolbar, .actions { display: flex; flex-wrap: wrap; gap: 12px; align-items: end; }
  .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 14px; }
  fieldset { border: 1px solid var(--border); border-radius: var(--radius); padding: 16px; }
  legend { padding: 0 6px; }
  label { display: grid; gap: 4px; color: var(--muted); }
  .texts { display: grid; gap: 10px; margin-top: 12px; }
  .texts .language { max-width: 260px; }
  .text-field { display: grid; gap: 4px; justify-items: start; }
  .text-field label { width: 100%; }
  textarea { resize: vertical; }
  input, select, textarea { font: inherit; background: var(--bg); color: var(--text); border: 1px solid var(--border); border-radius: 6px; padding: 7px 9px; width: 100%; box-sizing: border-box; }
  .unit, .hint { font-size: 12px; }
  .actions { margin-top: 18px; }
  .skins { display: grid; gap: 12px; }
  .skin-list { margin: 0; padding-left: 18px; }
  .skin-list li { margin: 4px 0; }
  .skin-list .small { margin-left: 8px; padding: 2px 8px; font-size: 0.85em; }
  .advanced { margin-top: 12px; display: grid; gap: 8px; }
  .advanced summary { cursor: pointer; }
  .advanced summary h3 { display: inline; }
  .danger { display: grid; gap: 8px; border-top: 1px solid var(--border); padding-top: 12px; }
</style>
