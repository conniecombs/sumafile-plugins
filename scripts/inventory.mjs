import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync, copyFileSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { plugins } from './catalog.mjs';

// Include every product UI, even those shipped as unopened .sfplugin files.
export async function writeInventory(root, sdk, configuration, output) {
  const helpers = join(sdk, 'scripts/lib/third-party-notices.mjs');
  const { rustComponents, nugetComponents, renderNotices } = await import(pathToFileURL(helpers).href);
  const graph = JSON.parse(execFileSync('cargo',
    ['metadata', '--format-version', '1', '--locked', '--filter-platform', 'x86_64-pc-windows-msvc'],
    { cwd: root, encoding: 'utf8', maxBuffer: 32 * 1024 * 1024 }));
  const backends = plugins.filter(p => !p.optional).map(p => `sumafile-${p.folder}-backend`);
  const crates = rustComponents(graph, backends);
  const manifests = [];
  const caches = new Set();
  for (const { folder, ui, framework } of plugins) {
    if (!ui) continue;
    const project = join(root, 'plugins', folder, 'ui', ui);
    const assets = JSON.parse(readFileSync(join(project, 'obj/project.assets.json'), 'utf8').replace(/^\uFEFF/, ''));
    for (const cache of Object.keys(assets.packageFolders)) caches.add(cache);
    manifests.push(join(project, 'bin', configuration, framework, ui + '.deps.json'));
  }
  const packages = nugetComponents(manifests, [...caches]);
  const { text, index } = renderNotices([...crates, ...packages], join(sdk, 'packaging/third-party'));
  writeFileSync(join(output, 'THIRD-PARTY.json'), JSON.stringify(index, null, 2) + '\n');
  writeFileSync(join(output, 'THIRD-PARTY-NOTICES.txt'), text);
  copyFileSync(join(root, 'LICENSE'), join(output, 'LICENSE.txt'));
}
