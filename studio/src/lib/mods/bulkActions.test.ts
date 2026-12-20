import { describe, expect, it, vi } from 'vitest';
import { RpcError } from '$lib/rpc/client';
import type { ModRow } from '$lib/rpc/types.gen';
import { memoryStore } from '$lib/storage';
import { FakePlatform } from '$lib/test/fakePlatform';
import { FakeRpc } from '$lib/test/fakeRpc';
import { messages, testTab, workspaceStatus } from '$lib/test/fixtures';
import { Session } from '$lib/stores/session.svelte';
import { installMods, installPlan, removeMods } from './bulkActions';

const row = (id: string, state: string, over: Partial<ModRow> = {}): ModRow => ({
  id, name: id[0].toUpperCase() + id.slice(1), version: '1.0.0', author: null, replacements: 1, skins: 0, state,
  enabled: state === 'notInstalled' ? null : true, dir: null, error: null, cooked: 'current', ...over,
});

function setup() {
  const rpc = new FakeRpc().on('workspace.status', () => workspaceStatus());
  const platform = new FakePlatform();
  const session = new Session(rpc, platform, memoryStore());
  session.workspace = workspaceStatus();
  return { rpc, platform, session, tab: testTab(session) };
}

/** What the game and workspace hold when the button is clicked; returns the rows, as a tab opened just now shows them. */
function listed(rpc: FakeRpc, rows: ModRow[], frameworkInstalled = true): ModRow[] {
  rpc.on('mods.list', () => ({ mods: rows, frameworkInstalled, frameworkOutdated: false }));
  return rows;
}

const done = (...ids: string[]) => ({ items: ids.map((id) => ({ id, error: null, warnings: [] })), notTried: [], stopped: null });
const ids = (rows: ModRow[]) => rows.map((r) => r.id);

describe('installPlan', () => {
  it('skips mods that are up to date or only in the game', () => {
    const plan = installPlan([row('red', 'changed'), row('blue', 'installed'), row('old', 'gameOnly'), row('new', 'notInstalled')]);

    expect([ids(plan.install), ids(plan.upToDate), ids(plan.gameOnly)]).toEqual([['red', 'new'], ['blue'], ['old']]);
  });

  it('installs an unchanged mod whose textures are not cooked', () => {
    expect(ids(installPlan([row('red', 'installed', { cooked: 'stale' }), row('blue', 'installed')]).install)).toEqual(['red']);
  });

  it('installs everything again when all of it is up to date', () => {
    const plan = installPlan([row('red', 'installed'), row('blue', 'installed'), row('old', 'gameOnly')]);

    expect([ids(plan.install), ids(plan.upToDate), ids(plan.gameOnly)]).toEqual([['red', 'blue'], [], ['old']]);
  });
});

describe('installMods', () => {
  it('asks once, installs what needs it and reports each failure', async () => {
    const { rpc, platform, session, tab } = setup();
    rpc.on('mods.installMany', () => ({
      items: [{ id: 'red', error: null, warnings: ['a big texture'] }, { id: 'blue', error: 'broken', warnings: [] }, { id: 'green', error: null, warnings: [] }],
      notTried: [], stopped: null,
    }));

    const left = await installMods(session, tab, listed(rpc, [row('red', 'changed', { enabled: false }), row('blue', 'notInstalled'), row('green', 'notInstalled'), row('same', 'installed'), row('old', 'gameOnly')]));

    expect(left).toEqual(['blue']);
    expect(rpc.callsTo('mods.installMany').map((c) => c.params)).toEqual([{ ids: ['red', 'blue', 'green'] }]);
    expect(platform.confirms).toHaveLength(1);
    expect(platform.confirms[0]).toContain('Install 3 mods into the game?');
    expect(platform.confirms[0]).toContain('1 already up to date is skipped.');
    expect(platform.confirms[0]).toContain('1 only in the game is skipped.');
    expect(platform.confirms[0]).toContain('1 is off and will be turned on.');
    expect(platform.confirms[0]).not.toContain('MelonLoader');
    const said = messages(session, tab).join('\n');
    expect(said).toContain('Installed 2 mods.');
    expect(said).toContain('Red: a big texture');
    expect(said).toContain("'Blue' was not installed: broken");
  });

  it('says so when it also installs the framework, and when everything is up to date already', async () => {
    const { rpc, platform, session, tab } = setup();
    rpc.on('mods.installMany', () => done('red'));

    await installMods(session, tab, listed(rpc, [row('red', 'installed')], false));

    expect(platform.confirms[0]).toContain("This also installs MelonLoader (if needed) and Tyrant's framework.");
    expect(platform.confirms[0]).toContain('already up to date; this copies it again');
  });

  it('keeps the mods it did not get to when the batch stops', async () => {
    const { rpc, session, tab } = setup();
    rpc.on('mods.installMany', () => ({ items: [{ id: 'red', error: null, warnings: [] }], notTried: ['blue'], stopped: 'close the game.' }));

    expect(await installMods(session, tab, listed(rpc, [row('red', 'changed'), row('blue', 'changed')]))).toEqual(['blue']);
    expect(messages(session, tab).join('\n')).toContain('Stopped: close the game. Not tried: Blue.');
  });

  it('does nothing when declined', async () => {
    const { rpc, platform, session, tab } = setup();
    platform.confirmAnswer = false;

    expect(await installMods(session, tab, listed(rpc, [row('red', 'changed')]))).toBeNull();
    expect(rpc.callsTo('mods.installMany')).toHaveLength(0);
  });

  it('asks about looks made in the game once for all mods; cancelling stops it', async () => {
    const { rpc, session, tab } = setup();
    rpc.on('mods.looksChanges', () => ({ changes: [{ folder: 'materials/skins/blue', gameChanged: true, projectChanged: false }] }));

    const running = installMods(session, tab, listed(rpc, [row('red', 'changed', { gameLooks: true }), row('blue', 'changed', { gameLooks: true })]));
    await vi.waitFor(() => expect(session.looksPrompt).toBeTruthy());
    expect(session.looksPrompt!.mods.map((m) => m.id)).toEqual(['red', 'blue']);
    session.looksPrompt!.answer(null);

    expect(await running).toBeNull();
    expect(rpc.callsTo('mods.installMany')).toHaveLength(0);
  });
});

describe('removeMods', () => {
  it('names every mod whose only copy it deletes, and leaves out mods that are not installed', async () => {
    const { rpc, platform, session, tab } = setup();
    rpc.on('mods.removeMany', () => done('red', 'old', 'older'));

    const left = await removeMods(session, tab, listed(rpc, [row('red', 'installed'), row('old', 'gameOnly'), row('older', 'gameOnly'), row('new', 'notInstalled')]));

    expect(left).toEqual([]);
    expect(platform.confirms[0]).toContain('Remove 3 mods from the game?');
    expect(platform.confirms[0]).toContain('Only in the game, so this deletes the only copy: Old, Older.');
    expect(platform.confirms[0]).toContain('puts it last in the load order');
    expect(rpc.callsTo('mods.removeMany').map((c) => c.params)).toEqual([{ ids: ['red', 'old', 'older'] }]);
    expect(messages(session, tab).join('\n')).toContain('Removed 3 mods from the game.');
  });

  it('does not call it the only copy once its looks were copied to the workspace', async () => {
    const { rpc, platform, session, tab } = setup();
    const list = { mods: [row('old', 'installed')], frameworkInstalled: true, frameworkOutdated: false };
    const old = listed(rpc, [row('old', 'gameOnly', { gameLooks: true })]);
    rpc.on('mods.copyFromGame', () => {
      rpc.on('mods.list', () => list);
      return { id: 'old', problems: [], mods: list, extracted: 0 };
    });
    rpc.on('mods.removeMany', () => done('old'));

    const running = removeMods(session, tab, old);
    await vi.waitFor(() => expect(session.looksPrompt).toBeTruthy());
    session.looksPrompt!.answer({ bringIn: {}, copy: ['old'] });

    expect(await running).toEqual([]);
    expect(platform.confirms[0]).not.toContain('only copy');
  });

  it('does nothing when declined, and keeps what failed', async () => {
    const { rpc, platform, session, tab } = setup();
    platform.confirmAnswer = false;
    expect(await removeMods(session, tab, listed(rpc, [row('red', 'installed')]))).toBeNull();
    expect(rpc.callsTo('mods.removeMany')).toHaveLength(0);

    platform.confirmAnswer = true;
    rpc.on('mods.removeMany', () => ({ items: [{ id: 'red', error: 'in use', warnings: [] }], notTried: [], stopped: null }));
    expect(await removeMods(session, tab, listed(rpc, [row('red', 'installed')]))).toEqual(['red']);
    expect(messages(session, tab).join('\n')).toContain("'Red' was not removed: in use");
  });
});

describe('a list that changed since the tab read it', () => {
  it('asks about looks saved in the game since', async () => {
    for (const run of [installMods, removeMods]) {
      const { rpc, session, tab } = setup();
      listed(rpc, [row('red', 'changed', { gameLooks: true })]);
      rpc.on('mods.looksChanges', () => ({ changes: [{ folder: 'materials/skins/blue', gameChanged: true, projectChanged: false }] }));

      const running = run(session, tab, [row('red', 'installed')]);
      await vi.waitFor(() => expect(session.looksPrompt).toBeTruthy());
      session.looksPrompt!.answer(null);

      expect(await running).toBeNull();
    }
  });

  it('installs a mod edited since', async () => {
    const { rpc, platform, session, tab } = setup();
    listed(rpc, [row('red', 'changed'), row('blue', 'changed')], false);
    rpc.on('mods.installMany', () => done('red', 'blue'));

    await installMods(session, tab, [row('red', 'installed'), row('blue', 'changed')]);

    expect(rpc.callsTo('mods.installMany')[0]?.params).toEqual({ ids: ['red', 'blue'] });
    expect(platform.confirms[0]).toContain('This also installs MelonLoader');
  });

  it('names a mod whose workspace copy was deleted since as the only copy', async () => {
    const { rpc, platform, session, tab } = setup();
    listed(rpc, [row('red', 'gameOnly')]);
    rpc.on('mods.removeMany', () => done('red'));

    await removeMods(session, tab, [row('red', 'installed')]);

    expect(platform.confirms[0]).toContain('deletes the only copy: Red.');
  });

  it('says which mods are gone', async () => {
    const { rpc, session, tab } = setup();
    listed(rpc, [row('red', 'changed')]);
    rpc.on('mods.installMany', () => done('red'));

    await installMods(session, tab, [row('red', 'changed'), row('blue', 'changed')]);

    expect(rpc.callsTo('mods.installMany')[0]?.params).toEqual({ ids: ['red'] });
    expect(messages(session, tab).join('\n')).toContain("'Blue' is not there any more, so it was left out.");
  });

  it('changes nothing when the list cannot be read', async () => {
    for (const run of [installMods, removeMods]) {
      const { rpc, platform, session, tab } = setup();
      rpc.on('mods.list', () => {
        throw new RpcError('The disk is gone.', 'INTERNAL');
      });

      expect(await run(session, tab, [row('red', 'installed')])).toBeNull();
      expect(platform.confirms).toHaveLength(0);
      expect(messages(session, tab).join('\n')).toContain('The disk is gone.');
    }
  });
});

it('removes an installed mod whose workspace copy cannot be read, and warns about its looks', async () => {
  const { rpc, platform, session, tab } = setup();
  rpc.on('mods.removeMany', () => done('red'));
  const broken = row('red', 'notInstalled', { enabled: true, error: 'mod.json is broken' }); // how the list gives such a mod

  await removeMods(session, tab, listed(rpc, [broken]));

  expect(rpc.callsTo('mods.removeMany')[0]?.params).toEqual({ ids: ['red'] });
  expect(platform.confirms[0]).toContain('looks made in the game that would be lost: Red.');
});
