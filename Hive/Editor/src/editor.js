import * as monaco from 'monaco-editor/esm/vs/editor/editor.api.js';
import 'monaco-editor/esm/vs/basic-languages/markdown/markdown.contribution.js';

globalThis.MonacoEnvironment = {
    getWorker: () => new Worker(new URL('./editor.worker.js', import.meta.url), { type: 'module' })
};

monaco.editor.defineTheme('hive-dark', {
    base: 'vs-dark',
    inherit: true,
    rules: [],
    colors: {
        'editor.background': '#1c1d20',
        'editor.foreground': '#ffffff',
        'editorLineNumber.foreground': '#747579',
        'editorLineNumber.activeForeground': '#ffffff',
        'editor.lineHighlightBackground': '#252629',
        'editorCursor.foreground': '#ffffff'
    }
});

const editor = monaco.editor.create(document.getElementById('editor'), {
    model: null,
    theme: 'hive-dark',
    fontFamily: '"B612 Mono", monospace',
    fontSize: 14,
    minimap: { enabled: false },
    wordWrap: 'on',
    scrollBeyondLastLine: false,
    automaticLayout: true,
    padding: { top: 10, bottom: 10 },
    ariaLabel: 'Note editor'
});

const models = new Map();
const viewStates = new Map();
let activeId = null;
let revision = 0;
let applyingExternalChange = false;
const send = message => globalThis.invokeCSharpAction(JSON.stringify(message));

globalThis.hiveEditor = {
    updateNote(id, content) {
        const model = models.get(id);
        if (!model || model.getValue() === content) return;
        applyingExternalChange = true;
        try { model.setValue(content); }
        finally { applyingExternalChange = false; }
    },
    setNote(nextRevision, id, content) {
        if (nextRevision < revision) return;
        revision = nextRevision;
        if (activeId === id) return;
        if (activeId) viewStates.set(activeId, editor.saveViewState());

        if (!models.has(id)) {
            models.set(id, monaco.editor.createModel(
                content, 'markdown', monaco.Uri.parse('inmemory://hive/' + id + '.md')));
        }

        activeId = id;
        editor.setModel(models.get(id));
        if (viewStates.has(id)) editor.restoreViewState(viewStates.get(id));
    }
};

editor.onDidChangeModelContent(() => {
    if (activeId && !applyingExternalChange) send({ type: 'change', id: activeId, content: editor.getValue() });
});

send({ type: 'ready' });
