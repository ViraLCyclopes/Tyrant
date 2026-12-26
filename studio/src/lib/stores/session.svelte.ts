import { getContext, setContext } from 'svelte';
import { RpcError, asRpcError, type JobMethod, type ParamsOf, type Rpc } from '$lib/rpc/client';
import type { DumpRunResult, InstallInfo, ModLooksChangeDto, ModRow, RefreshAllResult, RpcJobs, WorkspaceStatus } from '$lib/rpc/types.gen';
import { keepGameLooks } from '$lib/mods/modActions';
import type { Platform } from '$lib/platform';
import type { KeyValueStore } from '$lib/storage';
import { summarizeRefresh } from '$lib/format';
import { toLevel } from '$lib/shell/log';
import { LogStore } from '$lib/shell/logStore.svelte';
import type { Tab } from '$lib/shell/tab.svelte';

export const SESSION_KEY = Symbol('tyrant-session');
const LAST_WORKSPACE = 'tyrant.lastWorkspace';
const FRAMEWORK_OFFERED = 'tyrant.frameworkOfferedFor';
const RECENT_WORKSPACES = 'tyrant.recentWorkspaces';
const MAX_RECENT = 5;

export const START_GAME_WARNING =
  'This starts Prehistoric Kingdom through Steam, reads its game data at the main menu and closes it again (about a minute; longer the first time after a game update). Leave the game alone until it closes. Continue?';

/** One mod in the Bring in looks dialog: the folders the in-game editor changed, or (gameOnly) a mod only in the game with looks made there. */
export interface LooksPromptMod {
  id: string;
  name: string;
  changes: ModLooksChangeDto[];
  gameOnly: boolean;
}

/** What to keep: per mod, the material folders whose game copy comes into the workspace; and the game-only mods to copy there. */
export interface LooksAnswer {
  bringIn: Record<string, string[]>;
  copy: string[];
}

/** The Bring in looks dialog (shown by the shell) while an action waits for its answer; null answers Cancel. */
export interface LooksPrompt {
  action: string;
  mods: LooksPromptMod[];
  answer: (answer: LooksAnswer | null) => void;
}

export interface ActiveJob {
  id: string | null;
  title: string;
  fraction: number;
  message: string;
  cancel: (() => Promise<void>) | null;
}

/** App state shared by every tab: the game, the open workspace, the running job and the log. */
export class Session {
  install = $state<InstallInfo | null>(null);
  workspace = $state<WorkspaceStatus | null>(null);
  /** A session-level error (core stopped, workspace could not open), shown above every tab. Tabs show their own. */
  error = $state<RpcError | null>(null);
  readonly log = new LogStore();
  job = $state<ActiveJob | null>(null);
  recent = $state<string[]>([]);
  ready = $state(false);
  /** Looks made in the game that an install, remove, delete or uninstall would throw away, while the user picks what to keep. */
  looksPrompt = $state.raw<LooksPrompt | null>(null);
  /** The workspace action that failed last, so an error's fix button repeats it on the right folder. */
  private lastFailed: { kind: 'open' | 'create'; dir: string } | null = null;

  constructor(
    readonly rpc: Rpc,
    readonly platform: Platform,
    readonly store: KeyValueStore,
    private readonly now: () => number = () => Date.now(),
  ) {
    this.recent = readList(store.get(RECENT_WORKSPACES));
    rpc.onLog((n) => this.log.add({ level: toLevel(n.level), message: n.message, tab: null }));
    rpc.onCoreExit((info) => {
      this.job = null;
      const message =
        info.error ??
        (info.restarting
          ? 'The Tyrant core stopped unexpectedly and was restarted; the running task was stopped.'
          : 'The Tyrant core stopped and could not be restarted. Restart Tyrant.');
      this.error = new RpcError(message, 'SIDECAR_EXITED');
    });
    rpc.onCoreStarted(() => {
      const dir = this.workspace?.dir;
      if (dir) void this.reopen(dir);
    });
  }

  /** A message for the tab that asked (or every tab when none did, e.g. after a reload). */
  private tell(message: string, tab?: Tab): void {
    if (tab) tab.info(message);
    else this.log.add({ level: 'info', message, tab: null });
  }

  private report(error: RpcError, tab?: Tab): void {
    if (tab) tab.fail(error);
    else this.error = error;
  }

  get busy(): boolean {
    return this.job !== null;
  }

  /** For background loads (table queries, lookups): keeps the error the user is reading and reports only its own failure. */
  async quietly<T>(work: () => Promise<T>): Promise<T | null> {
    try {
      return await work();
    } catch (e) {
      this.error = asRpcError(e);
      return null;
    }
  }

  /** Runs a user action: clears the previous error, shows a new one, returns null on failure. */
  async safely<T>(work: () => Promise<T>): Promise<T | null> {
    this.error = null;
    try {
      return await work();
    } catch (e) {
      this.error = asRpcError(e);
      return null;
    }
  }

  /** First run: reopen the last workspace; otherwise find the game so a workspace can be created. */
  async start(): Promise<void> {
    const last = this.store.get(LAST_WORKSPACE);
    if (last && (await this.openWorkspace(last))) {
      this.ready = true;
      void this.resumeRunningJob();
      void this.offerFrameworkUpdate();
      return;
    }
    // Forget it only when the folder is no longer a workspace; a missing core or a moved game is recoverable.
    if (last && this.error?.code === 'WORKSPACE_INVALID') this.store.remove(LAST_WORKSPACE);
    try {
      this.install = await this.rpc.call('install.detect', {});
    } catch (e) {
      this.error ??= asRpcError(e); // keep the more useful "could not open the last workspace" error
    }
    this.ready = true;
  }

  async detectGame(gamePath?: string): Promise<boolean> {
    const info = await this.safely(() => this.rpc.call('install.detect', { gamePath: gamePath ?? null }));
    if (info) this.install = info;
    return info !== null;
  }

  async openWorkspace(dir: string, gamePath?: string): Promise<boolean> {
    const status = await this.safely(() => this.rpc.call('workspace.open', { dir, gamePath: gamePath ?? null }));
    this.lastFailed = status ? null : { kind: 'open', dir };
    if (status) this.useWorkspace(status);
    else if (this.error?.code === 'WORKSPACE_INVALID') this.forgetRecent(dir); // the folder is gone or no longer a workspace
    return status !== null;
  }

  private forgetRecent(dir: string) {
    const kept = this.recent.filter((d) => d.toLowerCase() !== dir.toLowerCase());
    if (kept.length === this.recent.length) return;
    this.recent = kept;
    this.store.set(RECENT_WORKSPACES, JSON.stringify(this.recent));
  }

  async createWorkspace(dir: string): Promise<boolean> {
    const status = await this.safely(() => this.rpc.call('workspace.create', { dir, gamePath: this.install?.rootDir ?? null }));
    this.lastFailed = status ? null : { kind: 'create', dir };
    if (status) this.useWorkspace(status);
    return status !== null;
  }

  /**
   * After Tyrant was updated: offer once to bring the game's framework up to date. Once per Tyrant and framework version,
   * because a beta and its release bring different builds with the same framework number.
   */
  async offerFrameworkUpdate(tab?: Tab): Promise<void> {
    if (this.workspace?.framework !== 'outdated') return;
    const tyrant = await this.platform.appVersion().catch(() => '');
    const ws = this.workspace;
    const offer = `${tyrant}/${ws?.frameworkBundled ?? ''}`;
    if (ws?.framework !== 'outdated' || this.store.get(FRAMEWORK_OFFERED) === offer) return;
    this.store.set(FRAMEWORK_OFFERED, offer);
    const inGame = ws.frameworkInGame === ws.frameworkBundled ? 'an older build of it' : (ws.frameworkInGame ?? 'an older one');
    const yes = await this.platform.confirm(
      `This Tyrant brings framework ${ws.frameworkBundled}; the game has ${inGame}. Update Tyrant in game now? Close the game first.`,
      'Update Tyrant in game',
    );
    if (yes) await this.runJob('dump.install', undefined, 'Update Tyrant in game', tab);
  }

  async refreshStatus(): Promise<void> {
    if (!this.workspace) return;
    try {
      this.workspace = await this.rpc.call('workspace.status');
    } catch {
      // keep whatever error the action that just finished reported
    }
  }

  /**
   * Runs a job with progress in the status line; its start, each new progress message and any error go to the tab that
   * started it. Returns the result, or null if it failed (error reported) or was cancelled.
   */
  async runJob<M extends JobMethod>(method: M, params: ParamsOf<M>, title: string, tab?: Tab): Promise<RpcJobs[M] | null> {
    if (this.job) return null;
    if (tab) tab.error = null;
    else this.error = null;
    this.job = { id: null, title, fraction: 0, message: 'Starting…', cancel: null };
    this.tell(`${title} started.`, tab);
    const progress = this.progressLog(tab);
    try {
      const handle = await this.rpc.job(method, params, (fraction, message) => {
        progress.add(message);
        if (!this.job) return;
        this.job.fraction = fraction;
        this.job.message = message;
      });
      if (this.job) {
        this.job.id = handle.id;
        this.job.cancel = () => handle.cancel();
      }
      const result = await handle.done;
      progress.flush();
      return result;
    } catch (e) {
      progress.flush();
      const error = asRpcError(e);
      if (error.code === 'CANCELLED') this.tell(`${title} was cancelled.`, tab);
      else if (error.code !== 'SIDECAR_EXITED') this.report(error, tab); // a core exit was already explained
      return null;
    } finally {
      this.job = null;
      await this.refreshStatus();
    }
  }

  /**
   * Job progress for the log, without flooding it: a message that only differs in its numbers ("Waiting for the game
   * (12 s)") is logged once, and a burst ("Exporting T_A", "Exporting T_B", …) is thinned to about one a second, keeping
   * the last one (flushed when the job ends). The status line still shows every message.
   */
  private progressLog(tab?: Tab): { add(message: string): void; flush(): void } {
    const shape = (message: string) => message.replace(/\d+/g, '#');
    let lastShape = '';
    let lastAt = -Infinity;
    let pending: string | null = null;
    const log = (message: string) => {
      this.tell(message, tab);
      lastShape = shape(message);
      lastAt = this.now();
      pending = null;
    };
    return {
      add: (message) => {
        if (!message || shape(message) === lastShape) return;
        if (this.now() - lastAt >= 1000) log(message);
        else pending = message;
      },
      flush: () => {
        if (pending !== null && shape(pending) !== lastShape) log(pending);
      },
    };
  }

  /** After a window reload the core may still be running a job: show it again (progress, Cancel) until it ends. */
  async resumeRunningJob(): Promise<void> {
    if (this.job) return;
    const current = (await this.quietly(() => this.rpc.call('job.current')))?.job;
    if (!current || this.job) return;
    this.job = { id: current.jobId, title: current.title, fraction: current.fraction, message: current.message, cancel: null };
    const handle = this.rpc.attachJob(current.jobId, (fraction, message) => {
      if (!this.job) return;
      this.job.fraction = fraction;
      this.job.message = message;
    });
    this.job.cancel = () => handle.cancel();
    try {
      await handle.done;
      this.tell(`${current.title} finished.`);
    } catch (e) {
      const error = asRpcError(e);
      if (error.code === 'CANCELLED') this.tell(`${current.title} was cancelled.`);
      else if (error.code !== 'SIDECAR_EXITED') this.report(error);
    } finally {
      this.job = null;
      await this.refreshStatus();
    }
  }

  async cancelJob(): Promise<void> {
    await this.job?.cancel?.();
  }

  async refreshAll(tab?: Tab): Promise<RefreshAllResult | null> {
    if (this.workspace?.dumper === 'installed' && !(await this.platform.confirm(START_GAME_WARNING, 'Refresh all'))) return null;
    const result = await this.runJob('workspace.refreshAll', undefined, 'Refresh all', tab);
    if (!result) return null;
    const rest = result.steps.filter((s) => s.status !== 'failed');
    if (rest.length) this.tell(summarizeRefresh({ steps: rest }), tab);
    // Last, so the status line shows them: a step that failed leaves its data stale.
    for (const s of result.steps) if (s.status === 'failed') this.report(new RpcError(`${s.name} failed: ${s.message}`, 'REFRESH_FAILED'), tab);
    return result;
  }

  async runDump(tab?: Tab): Promise<DumpRunResult | null> {
    if (!(await this.platform.confirm(START_GAME_WARNING, 'Run data dump'))) return null;
    return this.runJob('dump.run', { timeoutSeconds: 900 }, 'Data dump', tab);
  }

  /** Shows the Bring in looks dialog; resolves with what to keep, or null when cancelled. */
  askLooks(action: string, mods: LooksPromptMod[]): Promise<LooksAnswer | null> {
    this.looksPrompt?.answer(null); // one at a time: an older question counts as cancelled
    return new Promise((resolve) => {
      const prompt: LooksPrompt = {
        action,
        mods,
        answer: (answer) => {
          if (this.looksPrompt === prompt) this.looksPrompt = null;
          resolve(answer);
        },
      };
      this.looksPrompt = prompt;
    });
  }

  /** Removes Tyrant from the game after asking: this also deletes every installed mod, some of which may exist nowhere else. */
  async uninstallDumper(tab?: Tab): Promise<void> {
    let installed: ModRow[] = [];
    let unlisted: string | null = null; // why the installed mods could not be listed (and so not checked for looks made in the game)
    try {
      installed = (await this.rpc.call('mods.list')).mods.filter((m) => m.state !== 'notInstalled');
    } catch (e) {
      unlisted = asRpcError(e).message;
    }
    if (unlisted === null && tab && !(await keepGameLooks(this, tab, installed, 'Uninstalling Tyrant from the game'))) return;
    // Never assume no looks: when they could not be checked, the question says so first and the user decides.
    const unchecked =
      unlisted !== null
        ? `Tyrant could not list the installed mods (${unlisted}), so it could not check them for looks made in the game: any there would be lost with them.`
        : !tab && installed.some((m) => m.gameLooks)
          ? 'Some installed mods have looks made in the game; they would be lost with them.'
          : '';
    const gameOnly = installed.filter((m) => m.state === 'gameOnly').length;
    const message = [
      unchecked,
      "Remove Tyrant from the game? This removes Tyrant's dumper and framework, and MelonLoader if Tyrant installed it and no other mods use it.",
      installed.length
        ? `It also removes ${installed.length} installed mod(s)${gameOnly ? `; ${gameOnly} of them ${gameOnly === 1 ? 'is' : 'are'} not in this workspace, so Tyrant cannot reinstall ${gameOnly === 1 ? 'it' : 'them'}` : ''}.`
        : '',
      'Mods in your workspace stay; you can install them again.',
      "Your animals' looks saved in parks (UserData\\Tyrant\\Looks) and your mask images (UserData\\Tyrant\\Masks) stay too.",
    ].filter(Boolean).join(' ');
    if (!(await this.platform.confirm(message, unchecked ? 'Uninstall anyway' : 'Uninstall from game'))) return;
    const result = tab ? await tab.safely(() => this.rpc.call('dump.uninstall')) : await this.safely(() => this.rpc.call('dump.uninstall'));
    if (result) this.tell(result.message, tab);
    await this.refreshStatus();
  }

  async copyDiagnostics(tab?: Tab): Promise<void> {
    const result = tab ? await tab.safely(() => this.rpc.call('app.diagnostics')) : await this.safely(() => this.rpc.call('app.diagnostics'));
    if (!result) return;
    await this.platform.copy(result.text);
    this.tell('Diagnostics copied to the clipboard; paste them into your bug report.', tab);
  }

  /** Handles the fix button of an error (raised by `tab`'s actions when given). */
  async applyFix(fix: string, tab?: Tab): Promise<void> {
    if (tab) tab.error = null;
    switch (fix) {
      case 'PICK_GAME_FOLDER': {
        const dir = await this.platform.pickFolder('Select the Prehistoric Kingdom folder');
        if (!dir) return;
        // Re-point the workspace whose open failed, not the one that happens to be open.
        const failedOpen = this.lastFailed?.kind === 'open' ? this.lastFailed.dir : null;
        const workspace = failedOpen ?? this.workspace?.dir;
        if (workspace) await this.openWorkspace(workspace, dir);
        else await this.detectGame(dir);
        return;
      }
      case 'PICK_WORKSPACE_FOLDER': {
        const creating = this.lastFailed?.kind === 'create';
        const dir = await this.platform.pickFolder(creating ? 'Choose an empty folder for the new workspace' : 'Open a workspace folder');
        if (!dir) return;
        if (creating) await this.createWorkspace(dir);
        else await this.openWorkspace(dir);
        return;
      }
      case 'REFRESH_WORKSPACE':
        await this.refreshAll(tab);
        return;
      case 'INSTALL_DUMPER':
        await this.runJob('dump.install', undefined, 'Install dumper', tab);
        return;
      case 'REINDEX_ASSETS':
        await this.runJob('assets.index', undefined, 'Asset index', tab);
        return;
    }
  }

  private useWorkspace(status: WorkspaceStatus): void {
    this.workspace = status;
    this.install = { rootDir: status.gameRoot, steamAppId: status.steamAppId, buildGuid: status.buildGuid };
    this.store.set(LAST_WORKSPACE, status.dir);
    this.recent = [status.dir, ...this.recent.filter((d) => d.toLowerCase() !== status.dir.toLowerCase())].slice(0, MAX_RECENT);
    this.store.set(RECENT_WORKSPACES, JSON.stringify(this.recent));
    this.openPreviews(status.dir);
  }

  /** Previews are files in <workspace>\cache\previews; the shell only serves that folder once asked. */
  private openPreviews(dir: string): void {
    void this.platform.allowPreviews(`${dir}\\cache\\previews`).catch((e: unknown) => {
      // without it previews show as broken images; the rest of the app is unaffected
      this.log.add({ level: 'warn', message: `Previews will not load: ${asRpcError(e).message}`, tab: null });
    });
  }

  /** After a core restart the new process has no workspace open; reopen it without hiding the restart message. */
  private async reopen(dir: string): Promise<void> {
    try {
      this.workspace = await this.rpc.call('workspace.open', { dir });
      this.openPreviews(dir);
    } catch (e) {
      this.error = asRpcError(e);
    }
  }
}

function readList(raw: string | null): string[] {
  try {
    const value: unknown = JSON.parse(raw ?? '[]');
    return Array.isArray(value) ? value.filter((v): v is string => typeof v === 'string') : [];
  } catch {
    return [];
  }
}

export function setSession(session: Session): void {
  setContext(SESSION_KEY, session);
}

export function getSession(): Session {
  return getContext<Session>(SESSION_KEY);
}
