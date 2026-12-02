// Glue between xterm.js and the TermDeck host (WebView2).
(function () {
  const host = window.chrome.webview;
  const post = (msg) => host.postMessage(msg);
  let defaultFontSize = 14;
  const themes = {
    dark: {
      background: '#1E1F22', foreground: '#DFE1E5', cursor: '#DFE1E5', cursorAccent: '#1E1F22',
      selectionBackground: '#3574F066',
      black: '#1E1F22', red: '#F2564F', green: '#5FB865', yellow: '#E5C07B',
      blue: '#4A9EFF', magenta: '#C678DD', cyan: '#2FB5D2', white: '#DFE1E5',
      brightBlack: '#6F737A', brightRed: '#FF7B72', brightGreen: '#7EE787', brightYellow: '#F2CC60',
      brightBlue: '#79B8FF', brightMagenta: '#D2A8FF', brightCyan: '#56D4DD', brightWhite: '#FFFFFF'
    },
    light: {
      background: '#FFFFFF', foreground: '#1E1F22', cursor: '#1E1F22', cursorAccent: '#FFFFFF',
      selectionBackground: '#3574F044',
      black: '#1E1F22', red: '#C4302B', green: '#2F8F3A', yellow: '#9A6B00',
      blue: '#1F6FD6', magenta: '#9C3DB8', cyan: '#0E89A6', white: '#C9CCD6',
      brightBlack: '#6C707E', brightRed: '#E5534B', brightGreen: '#3DA84A', brightYellow: '#B27C00',
      brightBlue: '#3574F0', brightMagenta: '#B657D1', brightCyan: '#15A3C4', brightWhite: '#8C8F94'
    }
  };

  const term = new Terminal({
    fontFamily: '"Cascadia Mono", "Cascadia Code", Consolas, "Courier New", monospace',
    fontSize: defaultFontSize,
    lineHeight: 1.1,
    cursorBlink: true,
    scrollback: 10000,
    allowTransparency: false,
    macOptionIsMeta: false,
    rightClickSelectsWord: false,
    theme: themes.dark
  });

  const fit = new FitAddon.FitAddon();
  term.loadAddon(fit);
  term.loadAddon(new WebLinksAddon.WebLinksAddon((event, uri) => post({ type: 'openUrl', url: uri })));

  const el = document.getElementById('terminal');
  term.open(el);

  const refit = () => { try { fit.fit(); } catch (e) { /* not visible yet */ } };
  refit();
  new ResizeObserver(refit).observe(el);

  term.onData((data) => post({ type: 'input', data }));
  term.onBinary((data) => post({ type: 'binary', data }));
  term.onResize(({ cols, rows }) => post({ type: 'resize', cols, rows }));

  const setFont = (size) => { term.options.fontSize = Math.max(8, Math.min(32, size)); refit(); };

  term.attachCustomKeyEventHandler((e) => {
    if (e.type !== 'keydown') return true;
    const ctrl = e.ctrlKey && !e.altKey && !e.metaKey;
    if (!ctrl) return true;

    // Copy: Ctrl+Shift+C, or Ctrl+C when text is selected (otherwise Ctrl+C sends ^C).
    if (e.code === 'KeyC' && (e.shiftKey || term.hasSelection())) {
      if (term.hasSelection()) { post({ type: 'copy', text: term.getSelection() }); term.clearSelection(); }
      e.preventDefault();
      return false;
    }
    // Paste: Ctrl+V / Ctrl+Shift+V. The host reads the clipboard and sends it back.
    if (e.code === 'KeyV') { post({ type: 'paste' }); e.preventDefault(); return false; }
    if (e.code === 'Tab') { post({ type: 'command', name: e.shiftKey ? 'prevTab' : 'nextTab' }); e.preventDefault(); return false; }
    if (!e.shiftKey && e.code === 'Backquote') { post({ type: 'command', name: 'togglePanel' }); e.preventDefault(); return false; }
    if (e.shiftKey && e.code === 'KeyW') { post({ type: 'command', name: 'closeTab' }); e.preventDefault(); return false; }
    if (e.code === 'Equal' || e.code === 'NumpadAdd') { setFont(term.options.fontSize + 1); e.preventDefault(); return false; }
    if (e.code === 'Minus' || e.code === 'NumpadSubtract') { setFont(term.options.fontSize - 1); e.preventDefault(); return false; }
    if (e.code === 'Digit0' || e.code === 'Numpad0') { setFont(defaultFontSize); e.preventDefault(); return false; }
    return true;
  });

  // Right-click: copy the selection if there is one, otherwise paste (PuTTY style).
  el.addEventListener('contextmenu', (e) => {
    e.preventDefault();
    if (term.hasSelection()) { post({ type: 'copy', text: term.getSelection() }); term.clearSelection(); }
    else post({ type: 'paste' });
  });

  // Ctrl + mouse wheel zooms the font.
  el.addEventListener('wheel', (e) => {
    if (!e.ctrlKey) return;
    e.preventDefault();
    setFont(term.options.fontSize + (e.deltaY < 0 ? 1 : -1));
  }, { passive: false });

  host.addEventListener('message', (e) => {
    const m = e.data;
    switch (m.type) {
      case 'output': term.write(m.data); break;
      case 'paste': if (m.text) term.paste(m.text); term.focus(); break;
      case 'focus': term.focus(); break;
      case 'clear': term.reset(); break;
      case 'theme':
        term.options.theme = m.light ? themes.light : themes.dark;
        document.body.style.background = term.options.theme.background;
        break;
      case 'font': if (m.size) { defaultFontSize = m.size; setFont(m.size); } break;
    }
  });

  post({ type: 'ready', cols: term.cols, rows: term.rows });
})();
