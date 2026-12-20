import type { ModBatchResult, ModRow, ModsListResult } from '$lib/rpc/types.gen';
import type { Tab } from '$lib/shell/tab.svelte';
import type { Session } from '$lib/stores/session.svelte';
import { keepGameLooks } from './modActions';

// Install to game and Remove from game for the mods ticked on the Mods tab: one question, one job, one report.

const mods = (n: number) => `${n} mod${n === 1 ? '' : 's'}`;
const are = (n: number) => (n === 1 ? 'is' : 'are');

/** Which ticked mods an install copies: not the ones only in the game, nor the up to date ones (unless all of them are). */
export function installPlan(rows: ModRow[]): { install: ModRow[]; upToDate: ModRow[]; gameOnly: ModRow[] } {
  const gameOnly = rows.filter((r) => r.state === 'gameOnly');
  const installable = rows.filter((r) => r.state !== 'gameOnly');
  const upToDate = installable.filter(isUpToDate);
  if (upToDate.length === installable.length) return { install: installable, upToDate: [], gameOnly };
  return { install: installable.filter((r) => !isUpToDate(r)), upToDate, gameOnly };
}

/** Unchanged since install, and its textures are cooked ('stale': an older Tyrant installed it, so installing again helps). */
function isUpToDate(row: ModRow): boolean {
  return row.state === 'installed' && row.cooked !== 'stale';
}

/** Whether a copy of the mod is in the game: a mod whose workspace mod.json cannot be read says notInstalled either way, but On is known. */
export function isInGame(row: ModRow): boolean {
  return row.state !== 'notInstalled' || row.enabled !== null;
}

/**
 * The ticked mods as they are now. The tab's list may be old: a mod edited in its own tab, looks saved in the game since.
 * Null when the list cannot be read (reported): then nothing may be installed or removed.
 */
async function readAgain(session: Session, tab: Tab, ticked: ModRow[]): Promise<{ list: ModsListResult; rows: ModRow[] } | null> {
  const list = await tab.safely(() => session.rpc.call('mods.list'));
  if (!list) return null;
  const rows: ModRow[] = [];
  for (const old of ticked) {
    const now = list.mods.find((m) => m.id === old.id);
    if (now) rows.push(now);
    else tab.warn(`'${old.name}' is not there any more, so it was left out.`);
  }
  return { list, rows };
}

/** Installs the ticked mods; returns the ids that failed or were not tried, or null when nothing ran. */
export async function installMods(session: Session, tab: Tab, ticked: ModRow[]): Promise<string[] | null> {
  const now = await readAgain(session, tab, ticked);
  if (!now) return null;
  const { rows } = now;
  const { install, upToDate, gameOnly } = installPlan(rows);
  if (!install.length) {
    tab.info('None of the selected mods can be installed: they are only in the game, or gone.');
    return null;
  }
  if (!(await keepGameLooks(session, tab, install, `Installing ${mods(install.length)} again`))) return null;
  const off = install.filter((r) => r.enabled === false).length;
  const message = [
    `Install ${mods(install.length)} into the game? No game file is replaced; Remove from game undoes it.`,
    !now.list.frameworkInstalled && "This also installs MelonLoader (if needed) and Tyrant's framework.",
    install.every(isUpToDate) && (install.length === 1 ? 'It is already up to date; this copies it again.' : 'They are all already up to date; this copies them again.'),
    upToDate.length > 0 && `${upToDate.length} already up to date ${are(upToDate.length)} skipped.`,
    gameOnly.length > 0 && `${gameOnly.length} only in the game ${are(gameOnly.length)} skipped.`,
    off > 0 && `${off} ${are(off)} off and will be turned on.`,
  ];
  if (!(await session.platform.confirm(message.filter(Boolean).join('\n\n'), 'Install to game'))) return null;
  const result = await session.runJob('mods.installMany', { ids: install.map((r) => r.id) }, `Install ${mods(install.length)}`, tab);
  return result && report(tab, rows, result, 'installed', (n) => `Installed ${mods(n)}. Start the game to see ${n === 1 ? 'it' : 'them'}.`);
}

/** Removes the ticked mods that are in the game; returns the ids that failed or were not tried, or null when nothing ran. */
export async function removeMods(session: Session, tab: Tab, ticked: ModRow[]): Promise<string[] | null> {
  const now = await readAgain(session, tab, ticked);
  if (!now) return null;
  const { rows } = now;
  const remove = rows.filter(isInGame);
  if (!remove.length) {
    tab.info('None of the selected mods is in the game.');
    return null;
  }
  if (!(await keepGameLooks(session, tab, remove, `Removing ${mods(remove.length)} from the game`))) return null;
  const onlyCopies = await stillOnlyInGame(session, remove);
  const unreadable = remove.filter((r) => r.state === 'notInstalled'); // keepGameLooks could not compare these
  const message = [
    `Remove ${mods(remove.length)} from the game?`,
    onlyCopies.length > 0 &&
      `Only in the game, so this deletes the only copy: ${onlyCopies.map((r) => r.name).join(', ')}. Use Copy to workspace first to keep ${onlyCopies.length === 1 ? 'it' : 'them'}.`,
    unreadable.length > 0 &&
      `The workspace copy cannot be read, so Tyrant cannot tell whether there are looks made in the game that would be lost: ${unreadable.map((r) => r.name).join(', ')}.`,
    'Installing a removed mod again puts it last in the load order, which can change which mod wins when two change the same thing.',
  ];
  if (!(await session.platform.confirm(message.filter(Boolean).join('\n\n'), 'Remove from game'))) return null;
  const result = await tab.safely(() => session.rpc.call('mods.removeMany', { ids: remove.map((r) => r.id) }));
  return result && report(tab, rows, result, 'removed', (n) => `Removed ${mods(n)} from the game.`);
}

/** The mods with no copy in the workspace, also after the looks question may have copied some there. */
async function stillOnlyInGame(session: Session, rows: ModRow[]): Promise<ModRow[]> {
  const gameOnly = rows.filter((r) => r.state === 'gameOnly');
  if (!gameOnly.some((r) => r.gameLooks)) return gameOnly;
  try {
    const now = (await session.rpc.call('mods.list')).mods;
    return gameOnly.filter((r) => now.find((m) => m.id === r.id)?.state === 'gameOnly');
  } catch {
    return gameOnly; // unknown: warn rather than delete an only copy unsaid
  }
}

function report(tab: Tab, rows: ModRow[], result: ModBatchResult, verb: string, summary: (n: number) => string): string[] {
  const name = (id: string) => rows.find((r) => r.id === id)?.name ?? id;
  const failed = result.items.filter((i) => i.error !== null);
  const count = result.items.length - failed.length;
  if (count) tab.info(summary(count));
  for (const item of result.items) for (const warning of item.warnings) tab.warn(`${name(item.id)}: ${warning}`);
  for (const item of failed) tab.warn(`'${name(item.id)}' was not ${verb}: ${item.error}`);
  if (result.stopped !== null) tab.warn(`Stopped: ${result.stopped} Not tried: ${result.notTried.map(name).join(', ')}.`);
  return [...failed.map((i) => i.id), ...result.notTried];
}
