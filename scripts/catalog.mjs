// Order is part of the host's plugin-set contract. Include the target framework
// so package verification and notice inventory both use the exact managed build.
const winUI = 'net10.0-windows10.0.19041.0';
const managed = 'net10.0-windows';
export const plugins = [
  { folder: 'sevenzip', id: 'com.sumafile.sevenzip' },
  { folder: 'remote', id: 'com.sumafile.remote', ui: 'SumaFile.Remote', framework: winUI },
  { folder: 'git', id: 'com.sumafile.git', ui: 'SumaFile.Git', framework: winUI },
  { folder: 'text-inspector', id: 'com.sumafile.textinspector', ui: 'SumaFile.TextInspector', framework: managed, optional: true },
  { folder: 'file-mix', id: 'com.sumafile.filemix', ui: 'SumaFile.FileMix', framework: managed, optional: true },
  { folder: 'intelligent-auto-tagger', id: 'com.sumafile.intelligentautotagger', ui: 'SumaFile.IntelligentAutoTagger', framework: winUI, optional: true },
];
