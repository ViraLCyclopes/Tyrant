import { describe, expect, it } from 'vitest';
import { LIGHTING_FIELDS, parseLighting, parseValues, toLightingJson, type LightingModel } from './lighting';

const empty: LightingModel = { sameAsSpecies: false, from: null, values: {}, colour: null };

describe('lighting blocks', () => {
  it('round-trips every start kind and values', () => {
    for (const json of [
      '{"from":"AnimalLighting_Skin","translucency":0.6,"translucencyColor":"#ff9a7a"}',
      '{"from":"none"}',
      '{"from":{"species":"Spinosaurus"},"furSheen":0.5}',
      '{"sheenIntensity":8}',
    ]) {
      const model = parseLighting(json)!;
      expect(JSON.parse(toLightingJson(model)!)).toEqual(JSON.parse(json));
    }
  });

  it('"species" is Same as species', () => {
    expect(parseLighting('"species"')?.sameAsSpecies).toBe(true);
    expect(toLightingJson({ ...empty, sameAsSpecies: true })).toBe('"species"');
  });

  it('an empty block is null both ways', () => {
    expect(toLightingJson(empty)).toBeNull();
    expect(toLightingJson(null)).toBeNull();
    expect(parseLighting(null)).toBeNull();
    expect(parseLighting('not json')).toBeNull();
  });

  it('reads a full set of values', () => {
    const v = parseValues('{"furSheen":0,"sheenIntensity":1,"sheenSharpness":0.6,"translucency":0.3,"viewDependency":0.8,"translucencyColor":"#ffffff"}')!;
    expect(v.translucency).toBe(0.3);
    expect(v.colour).toBe('#ffffff');
  });

  it('has the five numbers with the game ranges and help', () => {
    expect(LIGHTING_FIELDS.map((f) => f.key)).toEqual(['furSheen', 'sheenIntensity', 'sheenSharpness', 'translucency', 'viewDependency']);
    expect(LIGHTING_FIELDS.find((f) => f.key === 'sheenIntensity')?.max).toBe(8);
    expect(LIGHTING_FIELDS.find((f) => f.key === 'translucency')?.info).toBe('How much light shows through the animal when it is backlit, with a softer light wrap.');
  });
});
