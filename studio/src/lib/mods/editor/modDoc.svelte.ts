import { asRpcError, type RpcError, type Rpc } from '$lib/rpc/client';
import type { ModCheckReport, ModDetail } from '$lib/rpc/types.gen';
import type { Tab } from '$lib/shell/tab.svelte';

export type EditMethod =
  | 'mods.setDetails'
  | 'mods.addSpecies'
  | 'mods.addStartingSkin'
  | 'mods.makeStartingSkin'
  | 'mods.setSpecies'
  | 'mods.removeSpecies'
  | 'mods.setSpeciesIcon'
  | 'mods.setSpeciesPaleopediaPicture'
  | 'mods.setSpeciesStartingSkin'
  | 'mods.setSpeciesSwatch'
  | 'mods.setSpeciesPrefab'
  | 'mods.setSizes'
  | 'mods.removeSizeEdits'
  | 'mods.setPortraits'
  | 'mods.setSpeciesPortraits'
  | 'mods.renameSkin'
  | 'mods.removeSkin'
  | 'mods.arrangeSkins'
  | 'mods.setSkinOrder'
  | 'mods.setColors'
  | 'mods.setMaterials'
  | 'mods.setLighting'
  | 'mods.setMaterialFile'
  | 'mods.setSkinFile'
  | 'mods.copyBaseFile'
  | 'mods.setThumbnail'
  | 'mods.setCompression'
  | 'mods.removeReplacement'
  | 'mods.replaceModel'
  | 'mods.removeModel'
  | 'mods.rebuildModels'
  | 'mods.removeUnusedModels'
  | 'mods.clearRig'
  | 'mods.replaceSound'
  | 'mods.replaceSounds'
  | 'mods.removeSound'
  | 'mods.setSound'
  | 'mods.setPrefabField'
  | 'mods.resetPrefabField'
  | 'mods.removePrefabTarget';

/** Params for an edit, or a function building them from the mod as it is when the edit's turn comes (null: nothing to save). */
export type EditParams = Record<string, unknown> | ((detail: ModDetail) => Record<string, unknown> | null);

export interface EditOptions {
  /** False for a change undo cannot put back (deleted files): the history is forgotten. */
  undoable?: boolean;
}

/** What undo puts back: mod.json, the prefab settings files (file name to content), the material files (mod-relative path to content) and the size files (file name to content). */
interface Snapshot {
  manifest: string;
  prefabs: Record<string, string>;
  materials: Record<string, string>;
  sizes: Record<string, string>;
}

const snapshotOf = (d: ModDetail): Snapshot => ({ manifest: d.manifestJson, prefabs: d.prefabFiles ?? {}, materials: d.materialFiles ?? {}, sizes: d.sizeFiles ?? {} });

const CHECK_DELAY = 1000;
const MAX_UNDO = 100;

/** One mod open in an editor tab: its content, Check results, and undo/redo by snapshots of mod.json plus the prefab settings and material files. */
export class ModDoc {
  detail = $state.raw<ModDetail | null>(null);
  check = $state.raw<ModCheckReport | null>(null);
  canUndo = $state(false);
  canRedo = $state(false);
  private undoStack: Snapshot[] = [];
  private redoStack: Snapshot[] = [];
  private checkGeneration = 0;
  /** Edits, undo and redo run one at a time, each with the revision the previous one produced. */
  private queue: Promise<unknown> = Promise.resolve();

  constructor(
    readonly id: string,
    private readonly rpc: Rpc,
    private readonly tab: Tab,
    private readonly delay: (fn: () => void, ms: number) => unknown = (fn, ms) => setTimeout(fn, ms),
  ) {}

  async load(): Promise<boolean> {
    const detail = await this.tab.quietly(() => this.rpc.call('mods.get', { id: this.id }));
    if (!detail) return false;
    this.detail = detail;
    this.scheduleCheck(0);
    return true;
  }

  /** Saves one change (after any still running); on success the previous mod.json becomes an undo step. */
  edit(method: EditMethod, params: EditParams, options: EditOptions = {}): Promise<boolean> {
    return this.serial(async () => {
      const before = this.detail;
      if (!before) return false;
      const values = typeof params === 'function' ? params(before) : params;
      if (!values) return true; // nothing changed
      try {
        const next = (await this.rpc.call(method, { id: this.id, revision: before.revision, ...values } as never)) as ModDetail;
        // Model changes can retire files that manifest snapshots cannot restore.
        if (method === 'mods.replaceModel' || method === 'mods.removeModel' || options.undoable === false) this.undoStack = [];
        else this.push(this.undoStack, snapshotOf(before));
        this.redoStack = [];
        this.detail = next;
        this.sync();
        this.scheduleCheck(CHECK_DELAY);
        return true;
      } catch (e) {
        await this.failed(asRpcError(e));
        return false;
      }
    });
  }

  /** Remove skin (side list and skin page): with its files it cannot be undone, so the history is forgotten. */
  removeSkin(id: string, deleteFiles: boolean): Promise<boolean> {
    return this.edit('mods.removeSkin', { skin: id, deleteFiles }, { undoable: !deleteFiles });
  }

  undo(): Promise<void> {
    return this.serial(() => this.restore(this.undoStack, this.redoStack));
  }

  redo(): Promise<void> {
    return this.serial(() => this.restore(this.redoStack, this.undoStack));
  }

  private serial<T>(work: () => Promise<T>): Promise<T> {
    const run = this.queue.then(work, work);
    this.queue = run.catch(() => undefined);
    return run;
  }

  /**
   * The tab (or the app window) was shown again: if mod.json changed meanwhile, take the new content and forget undo (it would
   * overwrite it); if only the mod's files changed (a model sent from Blender), take the new files and keep undo.
   */
  refreshIfChanged(): Promise<void> {
    return this.serial(async () => {
      if (!this.detail) return;
      const latest = await this.tab.quietly(() => this.rpc.call('mods.get', { id: this.id }));
      if (!latest) return;
      if (latest.revision !== this.detail.revision) this.outsideChange(latest);
      else if (latest.filesStamp !== this.detail.filesStamp) this.detail = latest; // files only (a model sent from Blender): undo still fits
    });
  }

  /**
   * Re-reads the mod after an action that changed it but not through edit() (Add skin, Replace file…, Restore cutouts).
   * If mod.json changed, undo is forgotten: it would put back a version from before that change.
   */
  reload(): Promise<void> {
    return this.serial(async () => {
      const latest = await this.tab.quietly(() => this.rpc.call('mods.get', { id: this.id }));
      if (!latest) return;
      if (latest.revision !== this.detail?.revision) {
        this.undoStack = [];
        this.redoStack = [];
        this.sync();
      }
      this.detail = latest;
      this.scheduleCheck(CHECK_DELAY);
    });
  }

  async runCheck(): Promise<void> {
    const generation = ++this.checkGeneration;
    const report = await this.tab.quietly(() => this.rpc.call('mods.check', { id: this.id }));
    if (report && generation === this.checkGeneration) this.check = report;
  }

  private scheduleCheck(ms: number): void {
    const generation = ++this.checkGeneration;
    this.delay(() => {
      if (generation === this.checkGeneration) void this.runCheck();
    }, ms);
  }

  private async restore(from: Snapshot[], to: Snapshot[]): Promise<void> {
    const current = this.detail;
    const target = from.at(-1);
    if (!current || target === undefined) return;
    try {
      const next = await this.rpc.call('mods.restoreSnapshot', { id: this.id, revision: current.revision, manifest: target.manifest, prefabs: target.prefabs, materials: target.materials, sizes: target.sizes });
      from.pop();
      this.push(to, snapshotOf(current));
      this.detail = next;
      this.sync();
      this.scheduleCheck(CHECK_DELAY);
    } catch (e) {
      await this.failed(asRpcError(e));
    }
  }

  private async failed(error: RpcError): Promise<void> {
    if (error.code === 'MOD_CHANGED') {
      const latest = await this.tab.quietly(() => this.rpc.call('mods.get', { id: this.id }));
      if (latest) this.outsideChange(latest);
      return;
    }
    this.tab.fail(error);
  }

  private outsideChange(latest: ModDetail): void {
    this.detail = latest;
    this.undoStack = [];
    this.redoStack = [];
    this.sync();
    this.tab.info('mod.json, animals.db, language text, prefab or material settings files changed outside this tab; reloaded.');
    this.scheduleCheck(0);
  }

  private push(stack: Snapshot[], snapshot: Snapshot): void {
    stack.push(snapshot);
    if (stack.length > MAX_UNDO) stack.shift();
  }

  private sync(): void {
    this.canUndo = this.undoStack.length > 0;
    this.canRedo = this.redoStack.length > 0;
  }
}
