<script lang="ts">
  import { asRpcError } from '$lib/rpc/client';
  import type { ModDetail, ModLightingInfo, ModSkinDto } from '$lib/rpc/types.gen';
  import { getSession } from '$lib/stores/session.svelte';
  import {
    COLOUR_INFO, COLOUR_LABEL, GAME_DEFAULTS, LIGHTING_FIELDS, parseLighting, parseValues, SLOTS, startValue, toLightingJson,
    type LightingKey, type LightingModel, type LightingValues,
  } from './lighting';
  import type { ModDoc } from './modDoc.svelte';

  /**
   * The Lighting card of a skin, a species or a vanilla skin: translucency and fur sheen for the whole animal (the game's
   * lighting profiles). Start from a game preset, another species, none or what applies below, then change any value. Saves
   * like the other cards (undo for free); the slot meter counts the game's 15 lighting slots.
   */
  let { doc, skin, species, vanillaSkin }: { doc: ModDoc; skin?: ModSkinDto; species?: string; vanillaSkin?: { species: string; skin: string } } = $props();
  const session = getSession();
  let info = $state.raw<ModLightingInfo | null>(null);
  let reason = $state<string | null>(null);
  let generation = 0;

  const target = $derived(skin ? { skin: skin.id } : vanillaSkin ? { vanillaSkin: `${vanillaSkin.species}/${vanillaSkin.skin}` } : { species: species ?? '' });
  const isSkin = $derived(!!skin || !!vanillaSkin);
  const saved = $derived(doc.detail ? parseLighting(savedIn(doc.detail)) : null);
  /** A slider being dragged (not saved yet). */
  let live = $state.raw<LightingModel | null>(null);
  const shown = $derived(live ?? saved);

  function savedIn(detail: ModDetail): string | null {
    if (skin) return detail.skins.find((s) => s.id === skin.id)?.lightingJson ?? null;
    if (vanillaSkin) {
      const [sp, sk] = [vanillaSkin.species.toLowerCase(), vanillaSkin.skin.toLowerCase()];
      return detail.vanillaSkinLighting?.find((m) => m.species.toLowerCase() === sp && m.skin.toLowerCase() === sk)?.lightingJson ?? null;
    }
    const wanted = (species ?? '').toLowerCase();
    return detail.speciesLighting?.find((m) => m.species.toLowerCase() === wanted)?.lightingJson ?? null;
  }

  async function load() {
    const mine = ++generation;
    try {
      const r = await session.rpc.call('mods.lightingInfo', { id: doc.id, ...target });
      if (mine !== generation) return;
      info = r;
      reason = r.problem;
    } catch (e) {
      if (mine !== generation) return;
      info = null;
      reason = asRpcError(e).message;
    }
  }

  $effect(() => {
    void doc.detail?.revision; // the slots and what applies below change with every save
    void target;
    void load();
  });

  const inherited = $derived(parseValues(info?.inheritedValuesJson ?? null));
  const likeSpecies = $derived([...new Set((info?.presets ?? []).flatMap((p) => p.usedBy))].sort((a, b) => a.localeCompare(b)));

  /** The values the start gives: a preset's, none (the game's defaults), what applies below. */
  const start = $derived.by((): LightingValues => {
    const from = shown?.from;
    if (from && 'profile' in from) return parseValues(info?.presets.find((p) => p.asset === from.profile)?.valuesJson ?? null) ?? inherited ?? GAME_DEFAULTS;
    if (from && 'species' in from) {
      const preset = info?.presets.find((p) => p.usedBy.some((u) => u.toLowerCase() === from.species.toLowerCase()));
      return parseValues(preset?.valuesJson ?? null) ?? GAME_DEFAULTS;
    }
    if (from && 'none' in from) return GAME_DEFAULTS;
    return inherited ?? GAME_DEFAULTS;
  });

  const valueOf = (key: LightingKey): number => (shown && !shown.sameAsSpecies ? shown.values[key] : undefined) ?? start[key];
  const colour = $derived((shown && !shown.sameAsSpecies ? shown.colour : null) ?? start.colour);

  async function save(model: LightingModel | null) {
    live = model;
    await doc.edit('mods.setLighting', { ...target, lighting: toLightingJson(model) });
    live = null;
  }

  function base(): LightingModel {
    return shown && !shown.sameAsSpecies ? { ...shown, values: { ...shown.values } } : { sameAsSpecies: false, from: null, values: {}, colour: null };
  }

  function setStart(value: string) {
    if (value === 'species') return void save({ sameAsSpecies: true, from: null, values: {}, colour: null });
    const next = base();
    next.from = value === '' ? null : value === 'none' ? { none: true } : value.startsWith('like:') ? { species: value.slice(5) } : { profile: value };
    void save(next);
  }

  function setValue(key: LightingKey, value: number, commit: boolean) {
    const next = base();
    next.values[key] = value;
    if (commit) void save(next);
    else live = next;
  }

  function setColour(value: string) {
    const next = base();
    next.colour = value;
    void save(next);
  }

  const slots = $derived(info ? { mine: info.slotsThisMod, game: info.slotsGame, others: info.slotsOtherMods, free: SLOTS - info.slotsThisMod - info.slotsGame - info.slotsOtherMods } : null);
  const num = (e: Event) => Number((e.currentTarget as HTMLInputElement).value);
</script>

<fieldset class="lighting">
  <legend>Lighting</legend>
  {#if reason}<p class="hint">{reason}</p>{/if}
  {#if info}
    <div class="row">
      <span class="label">Start from</span>
      <select aria-label="Start from" value={startValue(shown, isSkin)} onchange={(e) => setStart(e.currentTarget.value)}>
        {#if isSkin}<option value="species">Same as species</option>{/if}
        <option value="">{isSkin ? 'The skin’s own (game)' : 'The game’s own'}</option>
        <option value="none">None (plain lighting)</option>
        {#each info.presets as p (p.asset)}<option value={p.asset}>Preset: {p.name}</option>{/each}
        {#each likeSpecies as s (s)}<option value={'like:' + s}>Like species: {s}</option>{/each}
      </select>
    </div>
    {#if shown?.sameAsSpecies}<p class="hint">Uses its species' lighting.</p>{/if}
    {#each LIGHTING_FIELDS as f (f.key)}
      <div class="slider" title={f.info}>
        <span class="label">{f.label}</span>
        <input type="range" aria-label={f.label} min={f.min} max={f.max} step="0.01" value={valueOf(f.key)}
          oninput={(e) => setValue(f.key, num(e), false)} onchange={(e) => setValue(f.key, num(e), true)} />
        <span>{valueOf(f.key).toFixed(2)}{shown && !shown.sameAsSpecies && shown.values[f.key] !== undefined ? '' : ' (start)'}</span>
      </div>
    {/each}
    <div class="slider" title={COLOUR_INFO}>
      <span class="label">{COLOUR_LABEL}</span>
      <input type="color" aria-label={COLOUR_LABEL} value={colour} onchange={(e) => setColour(e.currentTarget.value)} />
      <span>{colour}</span>
    </div>
    <div class="row">
      {#if shown}<button onclick={() => void save(null)}>Clear lighting</button>{/if}
    </div>
    {#if slots}
      <p class={slots.free < 0 ? 'meter over' : 'meter'}>
        Lighting slots: this mod uses {slots.mine} · the game {slots.game}{slots.others ? ` · other mods ${slots.others}` : ''} · {Math.max(0, slots.free)} free (of {SLOTS})
      </p>
      {#if slots.free < 0}<p class="hint">The game has room for 15 lighting profiles at once: the animals shown last fall back to plain lighting. Use presets, or give skins the same values.</p>{/if}
    {/if}
  {:else if !reason}
    <p class="hint">Loading the lighting…</p>
  {/if}
</fieldset>

<style>
  .lighting { border: 1px solid var(--border); border-radius: 6px; padding: 8px 10px; display: grid; gap: 8px; }
  .lighting p { margin: 0; }
  .slider, .row { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
  .label { color: var(--muted); min-width: 120px; }
  .meter { color: var(--muted); font-size: 12px; }
  .meter.over { background: var(--warn-bg); color: var(--warn-text); padding: 4px 6px; border-radius: 4px; }
</style>
