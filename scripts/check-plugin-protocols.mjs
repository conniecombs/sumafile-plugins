import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { plugins } from './catalog.mjs';

export const readSource = (path) => readFileSync(join(import.meta.dirname, '..', path), 'utf8');

function keys(table, label) {
  assert.ok(table && typeof table === 'object' && !Array.isArray(table), label + ' must be an object');
  const names = Object.keys(table);
  assert.ok(names.length, label + ' must not be empty');
  return names;
}

function requireLiterals(read, path, names) {
  const source = read(path);
  for (const name of names) {
    assert.ok(source.includes(JSON.stringify(name)), `Missing literal ${name} in ${path}`);
  }
}

// Keep both ends of the private protocols synchronized with the plugin's own documentation.
function checkBackend(read, plugin, model) {
  const root = `plugins/${plugin}`;
  const protocol = JSON.parse(read(`${root}/protocol.json`));
  assert.equal(protocol.plugin, `com.sumafile.${plugin}`);
  const methods = keys(protocol.methods, plugin + ' methods');
  const events = 'events' in protocol ? keys(protocol.events, plugin + ' events') : [];
  for (const method of methods) {
    const entry = protocol.methods[method];
    assert.ok(entry && 'params' in entry && 'result' in entry, method + ' needs params and result');
    for (const event of [entry.emits, entry.progressEvent]) {
      if (event !== undefined) assert.ok(events.includes(event), `${method} names undocumented event ${event}`);
    }
  }
  const names = [...methods, ...events];
  requireLiterals(read, `${root}/backend/src/handler.rs`, names);
  requireLiterals(read, `${root}/ui/SumaFile.${model}.Model/${model}Protocol.cs`, names);
  for (const error of keys(protocol.errors, plugin + ' errors')) {
    const { text, sources } = protocol.errors[error];
    assert.ok(typeof text === 'string' && text.length && Array.isArray(sources) && sources.length,
      error + ' needs text and at least one source');
    // A Rust format string supplies values for the documented <placeholders>.
    const prefix = text.split('<', 1)[0];
    for (const source of sources) {
      assert.ok(source.startsWith(root + '/') && !source.includes('..') && !source.includes('\\'),
        `Invalid source for ${error}`);
      assert.ok(prefix && read(source).includes('"' + prefix), `Missing text for ${error} in ${source}`);
    }
  }
}

export function checkPluginProtocols(read = readSource) {
  const host = JSON.parse(read('.sdk/SumaFile/ipc/schema/plugin/v1/protocol.json'));
  assert.equal(host.protocolVersion, 1);
  for (const { folder, id, ui, optional } of plugins) {
    const manifest = JSON.parse(read(`plugins/${folder}/plugin.json`));
    assert.equal(manifest.id, id);
    assert.equal(manifest.sdkVersion, host.sdkVersion, `Mismatched SDK for ${id}`);
    assert.equal(manifest.ui?.assembly, ui && `${ui}.dll`);
    if (optional) assert.equal(manifest.backend, undefined, `Unexpected backend for ${id}`);
  }
  requireLiterals(read, 'plugins/sevenzip/backend/src/handler.rs',
    keys(host.archiveEngineMethods, 'archiveEngineMethods'));
  checkBackend(read, 'remote', 'Remote');
  checkBackend(read, 'git', 'Git');
}

if (import.meta.main) {
  checkPluginProtocols();
  console.log('Plugin catalog and protocol checks passed.');
}
