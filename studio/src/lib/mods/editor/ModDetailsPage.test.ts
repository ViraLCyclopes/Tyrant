import { fireEvent, screen, waitFor } from '@testing-library/svelte';
import type { ModTexturesResult } from '$lib/rpc/types.gen';
import { describe, expect, it } from 'vitest';
import { Tab } from '$lib/shell/tab.svelte';
import { memoryStore } from '$lib/storage';
import { Session } from '$lib/stores/session.svelte';
import { FakePlatform } from '$lib/test/fakePlatform';
import { FakeRpc } from '$lib/test/fakeRpc';
import { renderWith } from '$lib/test/fixtures';
import { modDetail } from '$lib/test/modFixtures';
import { ModDoc } from './modDoc.svelte';
import ModDetailsPage from './ModDetailsPage.svelte';

describe('Mod details page', () => {
  it('says which other mods species it uses and whether they are installed', async () => {
    const detail = modDetail({ usesSpeciesFrom: [{ modId: 'mod-a', modName: 'Mod A', skins: 3, inWorkspace: true, installed: false, enabled: false }] });
    const rpc = new FakeRpc()
      .on('mods.get', () => detail)
      .on('mods.check', () => ({ errors: [], warnings: [], missingCutouts: [] }));
    const session = new Session(rpc, new FakePlatform(), memoryStore());
    const tab = new Tab('tab-mod', session.log, { retitle: () => {}, openTool: () => null });
    const doc = new ModDoc('red-spot', rpc, tab, () => {});
    await doc.load();
    renderWith(ModDetailsPage, session, { doc }, tab);
    expect(await screen.findByText(/Uses species from: Mod A/)).toBeInTheDocument();
    expect(screen.getByText(/not installed — 3 skins skipped/)).toBeInTheDocument();
  });

  it('says whether the mod folder’s cooked pack is up to date, and Cook textures writes it there', async () => {
    let pack = 'missing';
    const facts = (): ModTexturesResult => ({
      compression: 'auto',
      textures: [{ file: 'skins/blue/male_D.png', kind: 'colour', mode: 'auto', override: false, format: 'DXT1', width: 4, height: 4, bytes: 16 }],
      totalBytes: 16, pack, packBytes: pack === 'missing' ? 0 : 5 * 1024 * 1024,
    });
    const rpc = new FakeRpc()
      .on('mods.get', () => modDetail())
      .on('mods.check', () => ({ errors: [], warnings: [], missingCutouts: [] }))
      .on('mods.textures', facts)
      .on('mods.cookTextures', () => {
        pack = 'current';
        return { message: "Cooked 'red-spot's textures into C:\ws\mods\red-spot\textures.tpack.", path: 'C:\ws\mods\red-spot\textures.tpack' };
      });
    const session = new Session(rpc, new FakePlatform(), memoryStore());
    const tab = new Tab('tab-mod', session.log, { retitle: () => {}, openTool: () => null });
    const doc = new ModDoc('red-spot', rpc, tab, () => {});
    await doc.load();
    renderWith(ModDetailsPage, session, { doc }, tab);

    expect(await screen.findByText(/Not cooked yet/)).toBeInTheDocument();
    await fireEvent.click(screen.getByRole('button', { name: 'Cook textures' }));

    await waitFor(() => expect(rpc.callsTo('mods.cookTextures')[0]?.params).toEqual({ id: 'red-spot' }));
    expect(await screen.findByText(/textures\.tpack in the mod's folder is up to date \(5 MB\)/)).toBeInTheDocument();
  });

  it('says when the pack is out of date', async () => {
    const rpc = new FakeRpc()
      .on('mods.get', () => modDetail())
      .on('mods.check', () => ({ errors: [], warnings: [], missingCutouts: [] }))
      .on('mods.textures', () => ({ compression: 'auto', textures: [{ file: 'a.png', kind: 'colour', mode: 'auto', override: false, format: 'DXT1', width: 4, height: 4, bytes: 16 }], totalBytes: 16, pack: 'stale', packBytes: 2048 }));
    const session = new Session(rpc, new FakePlatform(), memoryStore());
    const tab = new Tab('tab-mod', session.log, { retitle: () => {}, openTool: () => null });
    const doc = new ModDoc('red-spot', rpc, tab, () => {});
    await doc.load();
    renderWith(ModDetailsPage, session, { doc }, tab);
    expect(await screen.findByText(/out of date/)).toBeInTheDocument();
  });

  it('has no size settings: they are on each species’ Size card', async () => {
    const rpc = new FakeRpc()
      .on('mods.get', () => modDetail())
      .on('mods.check', () => ({ errors: [], warnings: [], missingCutouts: [] }));
    const session = new Session(rpc, new FakePlatform(), memoryStore());
    const tab = new Tab('tab-mod', session.log, { retitle: () => {}, openTool: () => null });
    const doc = new ModDoc('red-spot', rpc, tab, () => {});
    await doc.load();
    renderWith(ModDetailsPage, session, { doc }, tab);
    await screen.findByText('Mod details');
    expect(screen.queryByText('Size ranges')).toBeNull();
    expect(screen.queryByText('Nursery size slider range')).toBeNull();
    expect(screen.queryByText('Breeding size range')).toBeNull();
    expect(screen.queryByRole('group', { name: 'Size limit' })).toBeNull();
    expect(rpc.callsTo("mods.sizeRanges")).toHaveLength(0);
  });

  async function withUnused(unused: { files: string[]; bytes: number }, remove?: () => { files: string[]; bytes: number }) {
    let current = unused;
    const rpc = new FakeRpc()
      .on('mods.get', () => modDetail())
      .on('mods.check', () => ({ errors: [], warnings: [], missingCutouts: [] }))
      .on('mods.unusedModels', () => current)
      .on('mods.removeUnusedModels', () => { current = remove?.() ?? { files: [], bytes: 0 }; return modDetail(); });
    const session = new Session(rpc, new FakePlatform(), memoryStore());
    const tab = new Tab('tab-mod', session.log, { retitle: () => {}, openTool: () => null });
    const doc = new ModDoc('red-spot', rpc, tab, () => {});
    await doc.load();
    renderWith(ModDetailsPage, session, { doc }, tab);
    return { rpc, doc };
  }

  it('says how much models the mod no longer uses take, and moves them to the Recycle Bin', async () => {
    const { rpc, doc } = await withUnused({ files: ['models/carch-1a2b3c4d.glb', 'models/carch-5e6f7a8b.glb'], bytes: 3720 * 1024 * 1024 });
    doc.canUndo = true;

    expect(await screen.findByText(/2 models this mod no longer uses take 3720 MB/)).toBeInTheDocument();
    await fireEvent.click(screen.getByRole('button', { name: 'Move them to the Recycle Bin' }));

    await waitFor(() => expect(rpc.callsTo('mods.removeUnusedModels')[0]?.params).toEqual({ id: 'red-spot', revision: modDetail().revision }));
    await waitFor(() => expect(screen.queryByText(/no longer uses/)).toBeNull());
    expect(doc.canUndo).toBe(false); // an older mod.json could name one of them
  });

  it('keeps naming the ones that could not be moved', async () => {
    await withUnused({ files: ['models/a-1a2b3c4d.glb', 'models/b-5e6f7a8b.glb'], bytes: 20 * 1024 * 1024 }, () => ({ files: ['models/a-1a2b3c4d.glb'], bytes: 10 * 1024 * 1024 }));

    await fireEvent.click(await screen.findByRole('button', { name: 'Move them to the Recycle Bin' }));

    expect(await screen.findByText(/1 model this mod no longer uses takes 10 MB/)).toBeInTheDocument();
  });

  it('says nothing about unused models when there are none', async () => {
    const { rpc } = await withUnused({ files: [], bytes: 0 });

    await waitFor(() => expect(rpc.callsTo('mods.unusedModels')).toHaveLength(1));
    expect(screen.queryByText(/no longer uses/)).toBeNull();
  });
});
