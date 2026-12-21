import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync, copyFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

// Reuse the pinned host notice rules. Include every product UI, even the two
// shipped as unopened .sfplugin files. Exclude the starter and test helpers.
export async function writeInventory(root, sdk, configuration, output) {
  const helpers = join(sdk, 'scripts/lib/third-party-notices.mjs');
  const { rustComponents, nugetComponents, renderNotices } = await import(pathToFileURL(helpers).href);
  const graph = JSON.parse(execFileSync('cargo',
    ['metadata', '--format-version', '1', '--locked', '--filter-platform', 'x86_64-pc-windows-msvc'],
    { cwd: root, encoding: 'utf8', maxBuffer: 32 * 1024 * 1024 }));
  const backends = ['sevenzip', 'remote', 'git'].map(name => 'sumafile-' + name + '-backend');
  const crates = rustComponents(graph, backends);
  const manifests = [];
  const caches = new Set();
  for (const name of ['git', 'remote', 'text-inspector', 'file-mix']) {
    const base = join(root, 'plugins', name);
    const { ui } = JSON.parse(readFileSync(join(base, 'plugin.json'), 'utf8'));
    const assembly = ui.assembly.slice(0, -4);
    const project = join(base, 'ui', assembly);
    const assets = JSON.parse(readFileSync(join(project, 'obj/project.assets.json'), 'utf8').replace(/^\uFEFF/, ''));
    for (const cache of Object.keys(assets.packageFolders)) caches.add(cache);
    const framework = name === 'git' || name === 'remote' ? 'net10.0-windows10.0.19041.0' : 'net10.0-windows';
    manifests.push(join(project, 'bin', configuration, framework, assembly + '.deps.json'));
  }
  const packages = nugetComponents(manifests, [...caches]);
  const { text, index } = renderNotices([...crates, ...packages], join(sdk, 'packaging/third-party'));
  writeFileSync(join(output, 'THIRD-PARTY.json'), JSON.stringify(index, null, 2) + '\n');
  writeFileSync(join(output, 'THIRD-PARTY-NOTICES.txt'), text);
  copyFileSync(join(root, 'LICENSE'), join(output, 'LICENSE.txt'));
}
