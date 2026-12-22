import { build } from 'esbuild';
import { copyFile, mkdir } from 'node:fs/promises';

await mkdir('wwwroot/fonts', { recursive: true });
await copyFile('../Assets/Fonts/B612Mono-Regular.ttf', 'wwwroot/fonts/B612Mono-Regular.ttf');
await copyFile('node_modules/monaco-editor/LICENSE', 'wwwroot/Monaco-LICENSE.txt');
await copyFile('node_modules/monaco-editor/ThirdPartyNotices.txt', 'wwwroot/Monaco-ThirdPartyNotices.txt');

await build({
    entryPoints: {
        editor: 'src/editor.js',
        'editor.worker': 'node_modules/monaco-editor/esm/vs/editor/editor.worker.js'
    },
    outdir: 'wwwroot',
    bundle: true,
    format: 'esm',
    target: 'es2022',
    loader: { '.ttf': 'file', '.woff': 'file', '.woff2': 'file', '.svg': 'file' },
    assetNames: 'assets/[name]-[hash]',
    minify: true,
    legalComments: 'eof'
});
