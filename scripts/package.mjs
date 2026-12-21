import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { closeSync, copyFileSync, mkdirSync, openSync, readFileSync, readSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';

// Plugin set v1. Order matches SumaFile's portable payload followed by the offline catalog.
const plugins = [
  { folder: 'sevenzip', id: 'com.sumafile.sevenzip' },
  { folder: 'remote', id: 'com.sumafile.remote', ui: 'SumaFile.Remote' },
  { folder: 'git', id: 'com.sumafile.git', ui: 'SumaFile.Git' },
  { folder: 'text-inspector', id: 'com.sumafile.textinspector', ui: 'SumaFile.TextInspector', optional: true },
  { folder: 'file-mix', id: 'com.sumafile.filemix', ui: 'SumaFile.FileMix', optional: true },
];

const digest = bytes => createHash('sha256').update(bytes).digest('hex');

export function exportPluginSet(root, output, configuration, sourceCommit, sdkCommit) {
  assert(['Debug', 'Release'].includes(configuration), 'Expected Debug or Release');
  for (const commit of [sourceCommit, sdkCommit]) assert.match(commit, /^[a-f0-9]{40}$/);
  mkdirSync(dirname(output), { recursive: true });
  mkdirSync(output); // Refuse existing directories, even empty ones.

  const files = {};
  const buffer = Buffer.allocUnsafe(1024 * 1024);
  function copy(source, path) {
    const file = join(output, path);
    mkdirSync(dirname(file), { recursive: true });
    copyFileSync(join(root, source), file);
    const hash = createHash('sha256');
    const fd = openSync(file, 'r');
    try {
      let size;
      while ((size = readSync(fd, buffer))) hash.update(buffer.subarray(0, size));
      files[path] = hash.digest('hex');
    } finally {
      closeSync(fd);
    }
  }

  const metadata = plugins.map(({ folder, id, ui, optional }) => {
    const source = `plugins/${folder}`;
    const manifest = readFileSync(join(root, source, 'plugin.json'));
    const doc = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(manifest));
    assert.equal(doc.id, id);
    const info = { id, version: doc.version, sdkVersion: doc.sdkVersion, manifestSha256: digest(manifest) };
    const bin = `${source}/ui/${ui}/bin/${configuration}`;
    if (optional) {
      copy(`target/marketplace/${configuration}/${ui}.sfplugin`, `marketplace/${ui}.sfplugin`);
      // Hash the inputs so the host's independent ZIP inspection detects stale packages.
      info.entries = { 'plugin.json': info.manifestSha256 };
      for (const file of [`${ui}.dll`, `${ui}.deps.json`]) {
        info.entries[file] = digest(readFileSync(join(root, bin, 'net10.0-windows', file)));
      }
    } else {
      const dest = `plugins/${id}`;
      const backend = `sumafile-${folder}-backend.exe`;
      copy(`${source}/plugin.json`, `${dest}/plugin.json`);
      copy(`target/${configuration.toLowerCase()}/${backend}`, `${dest}/${backend}`);
      if (ui) {
        for (const file of [`${ui}.dll`, `${ui}.Model.dll`, `${ui}.deps.json`]) {
          copy(`${bin}/net10.0-windows10.0.19041.0/${file}`, `${dest}/${file}`);
        }
      } else {
        for (const file of ['7za.exe', '7za.dll', '7zxa.dll', 'License.txt', 'SUMAFILE_BUNDLE.md']) {
          copy(`third_party/7zip/win-x64/${file}`, `${dest}/${file}`);
        }
      }
    }
    return info;
  });

  const index = { schemaVersion: 1, platform: 'win-x64', configuration, sourceCommit, sdkCommit, plugins: metadata, files };
  const data = JSON.stringify(index, null, 2) + '\n';
  writeFileSync(join(output, 'set.json'), data);
  return digest(data);
}
