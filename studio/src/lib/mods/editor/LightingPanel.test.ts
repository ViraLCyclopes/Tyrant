import { fireEvent, screen, waitFor } from '@testing-library/svelte';
import { describe, expect, it } from 'vitest';
import type { ModLightingInfo } from '$lib/rpc/types.gen';
import { Tab } from '$lib/shell/tab.svelte';
import { memoryStore } from '$lib/storage';
import { Session } from '$lib/stores/session.svelte';
import { FakePlatform } from '$lib/test/fakePlatform';
import { FakeRpc } from '$lib/test/fakeRpc';
import { renderWith } from '$lib/test/fixtures';
import { modDetail } from '$lib/test/modFixtures';
import LightingPanel from './LightingPanel.svelte';
import { ModDoc } from './modDoc.svelte';

const values = (t: number) => JSON.stringify({ furSheen: 0, sheenIntensity: 1, sheenSharpness: 0.6, translucency: t, viewDependency: 0.8, translucencyColor: '#ffffff' });

function info(over: Partial<ModLightingInfo> = {}): ModLightingInfo {
  return {
    presets: [
      { asset: 'P_TestGlow', name: 'Test glow', valuesJson: values(0.3), usedBy: ['Titanoboa'] },
      { asset: 'P_TestPelt', name: 'Test pelt', valuesJson: values(0), usedBy: [] },
    ],
    inheritedValuesJson: values(0.1), inheritedFrom: 'game', slotsGame: 7, slotsThisMod: 2, slotsOtherMods: 0, problem: null, ...over,
  };
}

async function setup(target: { skin?: string; species?: string }, lighting: ModLightingInfo = info()) {
  const detail = modDetail();
  const rpc = new FakeRpc()
    .on('mods.get', () => detail)
    .on('mods.check', () => ({ errors: [], warnings: [], missingCutouts: [] }))
    .on('mods.lightingInfo', () => lighting)
    .on('mods.setLighting', () => modDetail({ revision: 'r2' }));
  const session = new Session(rpc, new FakePlatform(), memoryStore());
  const tab = new Tab('tab-mod', session.log, { retitle: () => {}, openTool: () => null });
  tab.key = 'red-spot';
  const doc = new ModDoc('red-spot', rpc, tab, () => {});
  await doc.load();
  const skin = target.skin ? detail.skins.find((s) => s.id === target.skin) : undefined;
  renderWith(LightingPanel, session, { doc, skin, species: target.species }, tab);
  await screen.findByRole('combobox', { name: 'Start from' });
  return { rpc };
}

describe('LightingPanel', () => {
  it('lists the presets and saves the one picked', async () => {
    const { rpc } = await setup({ species: 'Carcharodontosaurus' });
    expect(screen.getByRole('option', { name: 'Preset: Test glow' })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'Like species: Titanoboa' })).toBeInTheDocument();
    await fireEvent.change(screen.getByRole('combobox', { name: 'Start from' }), { target: { value: 'P_TestGlow' } });
    await waitFor(() => expect(rpc.callsTo('mods.setLighting')[0]?.params).toMatchObject({ species: 'Carcharodontosaurus', lighting: '{"from":"P_TestGlow"}' }));
  });

  it('a slider change saves that value', async () => {
    const { rpc } = await setup({ species: 'Carcharodontosaurus' });
    const slider = screen.getByRole('slider', { name: 'Translucency' });
    expect((slider as HTMLInputElement).value).toBe('0.1'); // inherited from the game
    await fireEvent.change(slider, { target: { value: '0.7' } });
    await waitFor(() => expect(rpc.callsTo('mods.setLighting')[0]?.params).toMatchObject({ lighting: '{"translucency":0.7}' }));
  });

  it('a skin with nothing set shows Same as species', async () => {
    await setup({ skin: 'blue' });
    expect((screen.getByRole('combobox', { name: 'Start from' }) as HTMLSelectElement).value).toBe('species');
  });

  it('shows the dump note and keeps values editable', async () => {
    const note = 'Your game data is from before the December 2026 update and has no lighting presets: on the Workspace tab click Run data dump. You can still set your own values.';
    await setup({ species: 'Carcharodontosaurus' }, info({ presets: [], problem: note, inheritedValuesJson: null, inheritedFrom: 'none' }));
    expect(screen.getByText(note)).toBeInTheDocument();
    expect(screen.getByRole('slider', { name: 'Translucency' })).not.toBeDisabled();
  });

  it('shows the slot meter and warns past 15', async () => {
    await setup({ species: 'Carcharodontosaurus' });
    expect(screen.getByText('Lighting slots: this mod uses 2 · the game 7 · 6 free (of 15)')).toBeInTheDocument();
    await screen.findByRole('combobox', { name: 'Start from' });
  });

  it('warns when the slots run out', async () => {
    await setup({ species: 'Carcharodontosaurus' }, info({ slotsThisMod: 6, slotsOtherMods: 3 }));
    const meter = screen.getByText(/Lighting slots: this mod uses 6/);
    expect(meter).toHaveTextContent('other mods 3');
    expect(meter).toHaveClass('over');
  });
});
