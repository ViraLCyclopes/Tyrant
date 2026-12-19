/** A lighting block's start: a game profile, no profile, or another species' own profile. */
export type LightingStart = { profile: string } | { none: true } | { species: string };

export type LightingKey = 'furSheen' | 'sheenIntensity' | 'sheenSharpness' | 'translucency' | 'viewDependency';

/** An owner's "lighting" block (materials.json) as the panel edits it. */
export interface LightingModel {
  sameAsSpecies: boolean;
  from: LightingStart | null;
  values: Partial<Record<LightingKey, number>>;
  /** "#rrggbb", or null for the start's. */
  colour: string | null;
}

/** A complete set of values, as a profile holds them. */
export type LightingValues = Record<LightingKey, number> & { colour: string };

/** The game's AnimalLightingProfile numbers, with its ranges and Tyrant's help (the same copy as the in-game editor). */
export const LIGHTING_FIELDS: readonly { key: LightingKey; label: string; min: number; max: number; info: string }[] = [
  { key: 'furSheen', label: 'Fur sheen', min: 0, max: 1, info: 'A sheen along the fur that replaces the normal highlight. It only shows where the fur map has fur.' },
  { key: 'sheenIntensity', label: 'Sheen intensity', min: 0, max: 8, info: 'How bright the fur sheen is.' },
  { key: 'sheenSharpness', label: 'Sheen sharpness', min: 0, max: 1, info: 'High values narrow the sheen into a band across the fur; low values spread it over the whole coat.' },
  { key: 'translucency', label: 'Translucency', min: 0, max: 1, info: 'How much light shows through the animal when it is backlit, with a softer light wrap.' },
  { key: 'viewDependency', label: 'View dependency', min: 0, max: 1, info: 'How tightly the light that shows through gathers around the direction of the light.' },
];

export const COLOUR_LABEL = 'Translucency colour';
export const COLOUR_INFO = 'The colour of the light that shows through.';
export const SLOTS = 15;

/** A new profile's values in the game. */
export const GAME_DEFAULTS: LightingValues = { furSheen: 0, sheenIntensity: 1, sheenSharpness: 0.6, translucency: 0, viewDependency: 0.8, colour: '#ffffff' };

function parse(json: string | null): unknown {
  if (!json) return null;
  try {
    return JSON.parse(json);
  } catch {
    return null;
  }
}

export function parseLighting(json: string | null): LightingModel | null {
  const raw = parse(json);
  if (raw === 'species') return { sameAsSpecies: true, from: null, values: {}, colour: null };
  if (!raw || typeof raw !== 'object') return null;
  const map = raw as Record<string, unknown>;
  let from: LightingStart | null = null;
  if (map.from === 'none') from = { none: true };
  else if (typeof map.from === 'string') from = { profile: map.from };
  else if (map.from && typeof map.from === 'object' && typeof (map.from as { species?: unknown }).species === 'string')
    from = { species: (map.from as { species: string }).species };
  const values: Partial<Record<LightingKey, number>> = {};
  for (const f of LIGHTING_FIELDS) if (typeof map[f.key] === 'number') values[f.key] = map[f.key] as number;
  return { sameAsSpecies: false, from, values, colour: typeof map.translucencyColor === 'string' ? map.translucencyColor : null };
}

/** The block as materials.json writes it; null when it is empty (nothing to save). */
export function toLightingJson(model: LightingModel | null): string | null {
  if (!model) return null;
  if (model.sameAsSpecies) return '"species"';
  const map: Record<string, unknown> = {};
  if (model.from) map.from = 'none' in model.from ? 'none' : 'species' in model.from ? { species: model.from.species } : model.from.profile;
  for (const f of LIGHTING_FIELDS) if (model.values[f.key] !== undefined) map[f.key] = model.values[f.key];
  if (model.colour) map.translucencyColor = model.colour;
  return Object.keys(map).length ? JSON.stringify(map) : null;
}

/** A full set of values (a preset's, or what applies below); null when there is none. */
export function parseValues(json: string | null): LightingValues | null {
  const model = parseLighting(json);
  if (!model || model.sameAsSpecies) return null;
  return { ...GAME_DEFAULTS, ...model.values, colour: model.colour ?? GAME_DEFAULTS.colour };
}

/** The select value of a start: '' the game's own, 'species' Same as species, 'none', a preset's asset, or 'like:<species>'. */
export function startValue(model: LightingModel | null, skin: boolean): string {
  if (!model) return skin ? 'species' : '';
  if (model.sameAsSpecies) return 'species';
  if (!model.from) return '';
  if ('none' in model.from) return 'none';
  if ('species' in model.from) return 'like:' + model.from.species;
  return model.from.profile;
}
