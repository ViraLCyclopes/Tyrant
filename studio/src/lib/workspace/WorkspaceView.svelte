<script lang="ts">
  import BlenderCard from '$lib/blender/BlenderCard.svelte';
  import { getTab } from '$lib/shell/tab.svelte';
  import { getSession } from '$lib/stores/session.svelte';
  import { dumperLabel, formatDate, frameworkLine, outputLabel, summarizeDecompile, summarizeDump, summarizeIndex } from '$lib/format';

  const session = getSession();
  const tab = getTab();

  async function report<T>(work: Promise<T | null>, summary: (result: T) => string) {
    const result = await work;
    if (result !== null) tab.info(summary(result));
  }

  async function saveFrameworkZip() {
    const bundled = session.workspace?.frameworkBundled ?? '';
    const out = await session.platform.saveFile("Save Tyrant's framework for players without Tyrant", `Tyrant-Framework-${bundled}.zip`, 'zip');
    if (!out) return;
    const r = await tab.safely(() => session.rpc.call('game.packageFramework', { out }));
    if (r) tab.info(`Saved ${r.path}. Players unzip it into the game folder after installing MelonLoader.`);
  }

  async function switchReport(box: HTMLInputElement) {
    const on = box.checked;
    const status = await tab.safely(() => session.rpc.call('game.performanceReport', { on }));
    if (status) session.workspace = status; // the core's log line says what to do next
    else box.checked = session.workspace?.performanceReport ?? false; // nothing changed: show what is so
  }

  async function newWorkspace() {
    const dir = await session.platform.pickFolder('Choose an empty folder for the new workspace');
    if (dir) await session.createWorkspace(dir);
  }

  async function openWorkspace() {
    const dir = await session.platform.pickFolder('Open a workspace folder');
    if (dir) await session.openWorkspace(dir);
  }

  async function pickGame() {
    const dir = await session.platform.pickFolder('Select the Prehistoric Kingdom folder');
    if (!dir) return;
    if (session.workspace) await session.openWorkspace(session.workspace.dir, dir);
    else await session.detectGame(dir);
  }
</script>

<h1>Workspace</h1>

<section class="card" aria-labelledby="game-heading">
  <h2 id="game-heading">Game</h2>
  {#if session.install}
    <dl>
      <dt>Folder</dt><dd class="path">{session.install.rootDir}</dd>
      <dt>Build</dt><dd><code>{session.install.buildGuid}</code></dd>
      <dt>Steam app</dt><dd>{session.install.steamAppId ?? 'unknown'}</dd>
    </dl>
  {:else}
    <p class="hint">Prehistoric Kingdom was not found automatically. Pick its folder (the one with "Prehistoric Kingdom.exe").</p>
  {/if}
  <div class="row">
    <button onclick={pickGame} disabled={session.busy}>Change game folder…</button>
  </div>
</section>

<section class="card" aria-labelledby="workspace-heading">
  <h2 id="workspace-heading">Workspace</h2>
  {#if session.workspace}
    <p class="path">{session.workspace.dir}</p>
    <div class="row">
      <button onclick={() => session.platform.reveal(session.workspace!.dir)}>Show in Explorer</button>
      <button onclick={openWorkspace} disabled={session.busy}>Open another…</button>
      <button onclick={newWorkspace} disabled={session.busy}>New workspace…</button>
    </div>
  {:else}
    <p class="hint">A workspace is a folder where Tyrant keeps decompiled code, game data and exports. It is never inside the game folder.</p>
    <div class="row">
      <button class="primary" onclick={newWorkspace} disabled={session.busy || !session.install}>New workspace…</button>
      <button onclick={openWorkspace} disabled={session.busy}>Open workspace…</button>
    </div>
    {#if session.recent.length}
      <h3>Recent</h3>
      <ul class="recent">
        {#each session.recent as dir (dir)}
          <li><button class="link" onclick={() => session.openWorkspace(dir)} disabled={session.busy}>{dir}</button></li>
        {/each}
      </ul>
    {/if}
  {/if}
</section>

{#if session.workspace}
  {@const ws = session.workspace}
  {@const optional = ws.outputs.filter(o => o.optional)}
  {@const older = optional.filter(o => o.stale).length}
  {@const staleData = ws.outputs.filter(o => o.stale && !o.optional)}
  <section class="card" aria-labelledby="outputs-heading">
    <h2 id="outputs-heading">Workspace data</h2>
    {#if ws.stale && staleData.length === 1 && staleData[0].name === 'data'}
      <p class="warn">The game was updated. Only the game data is still from before, because it is read from the running game: choose {ws.dumper === 'installed' ? '' : 'Install Tyrant in game and then '}Run data dump below, and leave the game open until it closes by itself.</p>
    {:else if ws.stale}
      <p class="warn">The game was updated. Choose Refresh all to update the stale workspace data below.</p>
    {/if}
    <table class="grid outputs">
      <thead><tr><th>Output</th><th>Made</th><th>Status</th></tr></thead>
      <tbody>
        {#each ws.outputs.filter(o => !o.optional) as output (output.name)}
          <tr>
            <td>{outputLabel(output.name)}</td>
            <td>{formatDate(output.createdUtc)}</td>
            <td>{#if output.stale}<span class="badge warn">stale</span>{:else}<span class="badge ok">current</span>{/if}</td>
          </tr>
        {:else}
          <tr><td colspan="3" class="hint">Refresh all decompiles the default assemblies, indexes assets and dumps game data when the dumper is installed.</td></tr>
        {/each}
      </tbody>
    </table>
    <div class="row">
      <button class="primary" onclick={() => session.refreshAll(tab)} disabled={session.busy}>Refresh all</button>
      <button onclick={() => report(session.runJob('decompile.run', {}, 'Decompile', tab), summarizeDecompile)} disabled={session.busy}>Decompile code</button>
      <button onclick={() => report(session.runJob('assets.index', undefined, 'Asset index', tab), summarizeIndex)} disabled={session.busy}>Index assets</button>
    </div>
    {#if optional.length}
      <details class="optional">
        <summary>Optional exports and extra code ({optional.length}){older ? ' · ' + older + ' from an older build' : ''}</summary>
        <p class="hint">Refresh all leaves these files alone. Export assets or decompile extra assemblies again only when you need updated copies.</p>
        <table class="grid outputs">
          <thead><tr><th>Output</th><th>Made</th><th>Status</th></tr></thead>
          <tbody>
            {#each optional as output (output.name)}
              <tr>
                <td>{outputLabel(output.name)}</td>
                <td>{formatDate(output.createdUtc)}</td>
                <td>{#if output.stale}<span class="hint">older build</span>{:else}<span class="badge ok">current</span>{/if}</td>
              </tr>
            {/each}
          </tbody>
        </table>
      </details>
    {/if}
  </section>

  <section class="card" aria-labelledby="dumper-heading">
    <h2 id="dumper-heading">Tyrant in the game</h2>
    <p>Status: <strong>{dumperLabel(ws.dumper)}</strong></p>
    <p>{frameworkLine(ws)}{ws.loaderInGame ? ` · MelonLoader ${ws.loaderInGame}` : ''}</p>
    <p class="hint">MelonLoader plus two small Tyrant mods: the data dumper (it does nothing unless you run a dump) and the modding framework, which applies the mods you install from the Mods tab. No game file is replaced; Uninstall from game restores vanilla.</p>
    {#if ws.framework === 'outdated'}<p class="warn">Tyrant's files in the game (or MelonLoader) are missing, not the ones this Tyrant brings, or there twice (two MelonLoader versions), so mods or the data dump may fail. Update Tyrant in game (the game must be closed); your mods stay.</p>{/if}
    <div class="row"><button onclick={saveFrameworkZip} disabled={session.busy}>Save framework zip…</button></div>
    {#if ws.dumper === 'conflict'}
      <p class="warn">Another mod loader (BepInEx) or a version.dll or winhttp.dll that is not MelonLoader's is in the game folder. Remove it to use the dumper.</p>
    {:else}
      <div class="row">
        {#if ws.dumper === 'installed'}
          <button class="primary" onclick={() => report(session.runDump(tab), summarizeDump)} disabled={session.busy}>Run data dump</button>
          {#if ws.framework === 'outdated'}
            <button class="primary" onclick={() => report(session.runJob('dump.install', undefined, 'Update Tyrant in game', tab), (r) => r.message)} disabled={session.busy}>Update Tyrant in game</button>
          {/if}
          <button onclick={() => session.uninstallDumper(tab)} disabled={session.busy}>Uninstall from game</button>
        {:else}
          <button class="primary" onclick={() => report(session.runJob('dump.install', undefined, 'Install Tyrant in game', tab), (r) => r.message)} disabled={session.busy}>Install Tyrant in game</button>
        {/if}
      </div>
    {/if}
    {#if ws.dumper === 'installed' && ws.framework !== 'missing'}
      <h3>Is the game slow with mods?</h3>
      <label><input type="checkbox" checked={ws.performanceReport} onchange={(e) => switchReport(e.currentTarget)} disabled={session.busy} /> Write a performance report to the game's log</label>
      <p class="hint">Once a minute in a park: the game's speed, how much of it Tyrant's own code takes, how full the graphics memory is, how many animals come from mods and which mods' rig edits take the most time. Tick it, restart the game, play for a few minutes, then send the log file.{ws.framework === 'outdated' ? ' Update Tyrant in game first: older versions have no report.' : ''}</p>
      {#if ws.performanceReport}
        <div class="row"><button onclick={() => tab.safely(() => session.platform.reveal(`${ws.gameRoot}\\MelonLoader\\Latest.log`))}>Show log file</button></div>
      {/if}
    {/if}
  </section>
{/if}

{#if session.workspace}<BlenderCard />{/if}

<section class="card" aria-labelledby="support-heading">
  <h2 id="support-heading">Support</h2>
  <p class="hint">Diagnostics list versions, the game build and recent log lines (never game files), ready to paste into a bug report.</p>
  <button onclick={() => session.copyDiagnostics(tab)}>Copy diagnostics</button>
</section>

<style>
  .recent { list-style: none; padding: 0; margin: 0; display: grid; gap: 4px; }
  .outputs { width: 100%; }
  .optional { margin-top: 1rem; }
  .optional summary { cursor: pointer; }
</style>
