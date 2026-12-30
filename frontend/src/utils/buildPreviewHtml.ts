import type { GeneratedFileDto } from '../types'

/**
 * Bundles generated React/JSX source files into a self-contained HTML document
 * rendered inside a sandboxed iframe via srcDoc using Tailwind CDN, React UMD,
 * and Babel Standalone. Works directly in the browser without needing a cloud
 * preview server or dynamic port.
 */
function normalizeSource(raw: string): string {
  if (typeof raw !== 'string') return ''
  let s = raw
  // Handle double-escaped JSX strings returned by some LLMs (literal \" and \n instead of real quotes/newlines).
  if (s.includes('\\n') && !s.includes('\n')) {
    s = s
      .replace(/\\\\/g, '\u0000')
      .replace(/\\r\\n/g, '\n')
      .replace(/\\n/g, '\n')
      .replace(/\\t/g, '\t')
      .replace(/\\"/g, '"')
      .replace(/\\'/g, "'")
      .replace(/\u0000/g, '\\')
  }
  // LLMs sometimes emit escaped backticks (\`) and \${ inside JSX template literals.
  s = s.replace(/\\`/g, '`').replace(/\\\$\{/g, '${')
  return s
}

export function buildPreviewHtml(files: GeneratedFileDto[]): string {
  const fileMap: Record<string, string> = {}
  for (const f of files) {
    const clean = f.filePath.replace(/\\/g, '/').replace(/^\/+/, '')
    fileMap[clean] = normalizeSource(f.content)
  }

  // Safely embed JSON inside a <script> tag.
  const serializedFiles = JSON.stringify(fileMap).replace(/<\//g, '<\\/')

  return `<!doctype html>
<html lang="en">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>Nori Live Preview</title>
  <script src="https://cdn.tailwindcss.com"></script>
  <script crossorigin src="https://unpkg.com/react@18/umd/react.production.min.js"></script>
  <script crossorigin src="https://unpkg.com/react-dom@18/umd/react-dom.production.min.js"></script>
  <script src="https://unpkg.com/@babel/standalone/babel.min.js"></script>
  <style>
    body { margin: 0; background: #0f172a; color: #f8fafc; font-family: Inter, system-ui, sans-serif; }
    #nori-error { display: none; padding: 16px; margin: 16px; border-radius: 8px; background: #450a0a; border: 1px solid #ef4444; color: #fecaca; font-family: monospace; font-size: 12px; white-space: pre-wrap; }
  </style>
</head>
<body>
  <div id="root"></div>
  <div id="nori-error"></div>
  <script>
    (function () {
      const files = ${serializedFiles};
      const moduleCache = {};

      function showError(err) {
        const msg = err && err.message ? err.message : String(err);
        const el = document.getElementById('nori-error');
        if (el) {
          el.style.display = 'block';
          el.textContent = 'Preview error: ' + msg;
        }
        try {
          window.parent.postMessage({ type: 'NORI_PREVIEW_ERROR', error: msg }, '*');
        } catch (_postErr) {
          // ignore if blocked
        }
      }

      window.addEventListener('error', function (e) { showError(e.error || e.message); });

      // Automatically attach a clean Show/Hide toggle to any <input type="password"> inside previewed apps.
      function enhancePasswordInputs() {
        document.querySelectorAll('input[type="password"]').forEach(function (inp) {
          if (inp.dataset.noriPwEnhanced) return;
          inp.dataset.noriPwEnhanced = '1';
          const parent = inp.parentElement;
          if (!parent) return;
          const wrap = document.createElement('div');
          wrap.style.cssText = 'position:relative;width:100%;';
          parent.insertBefore(wrap, inp);
          wrap.appendChild(inp);
          const btn = document.createElement('button');
          btn.type = 'button';
          btn.textContent = 'Show';
          btn.setAttribute('aria-label', 'Toggle password visibility');
          btn.style.cssText = 'position:absolute;right:10px;top:50%;transform:translateY(-50%);font-size:11px;font-weight:600;color:#94a3b8;background:transparent;border:none;cursor:pointer;padding:2px 4px;';
          btn.addEventListener('click', function () {
            const hidden = inp.type === 'password';
            inp.type = hidden ? 'text' : 'password';
            btn.textContent = hidden ? 'Hide' : 'Show';
          });
          inp.style.paddingRight = '48px';
          wrap.appendChild(btn);
        });
      }
      new MutationObserver(enhancePasswordInputs).observe(document.body, { childList: true, subtree: true });

      // Provide safe in-memory localStorage fallback inside sandboxed iframes
      // so generated CRUD apps never throw SecurityError on Add/Edit/Delete.
      try {
        window.localStorage.setItem('__nori_test__', '1');
        window.localStorage.removeItem('__nori_test__');
      } catch (_secErr) {
        const mem = {};
        Object.defineProperty(window, 'localStorage', {
          value: {
            getItem: function (k) { return Object.prototype.hasOwnProperty.call(mem, k) ? mem[k] : null; },
            setItem: function (k, v) { mem[k] = String(v); },
            removeItem: function (k) { delete mem[k]; },
            clear: function () { Object.keys(mem).forEach(function (k) { delete mem[k]; }); }
          }
        });
      }

      // Clean icon lookup matching real Lucide SVG paths so each module/action shows the right icon.
      const ICON_PATHS = {
        dashboard: '<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/>',
        home: '<path d="M3 10.5 12 3l9 7.5V21a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z"/>',
        users: '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/>',
        user: '<path d="M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2"/><circle cx="12" cy="7" r="4"/>',
        calendar: '<rect x="3" y="4" width="18" height="18" rx="2"/><path d="M16 2v4M8 2v4M3 10h18"/>',
        clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
        plus: '<path d="M12 5v14M5 12h14"/>',
        edit: '<path d="M12 20h9"/><path d="M16.5 3.5a2.12 2.12 0 0 1 3 3L7 19l-4 1 1-4Z"/>',
        trash: '<path d="M3 6h18"/><path d="M8 6V4h8v2"/><path d="M19 6l-1 14H6L5 6"/><path d="M10 11v6M14 11v6"/>',
        search: '<circle cx="11" cy="11" r="7"/><path d="m21 21-4.3-4.3"/>',
        settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09a1.65 1.65 0 0 0-1-1.51 1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09a1.65 1.65 0 0 0 1.51-1 1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33h.01a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51h.01a1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82v.01a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/>',
        logout: '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><path d="m16 17 5-5-5-5"/><path d="M21 12H9"/>',
        login: '<path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4"/><path d="m10 17 5-5-5-5"/><path d="M15 12H3"/>',
        file: '<path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><path d="M14 2v6h6M8 13h8M8 17h6"/>',
        medical: '<path d="M4.8 2.3A.3.3 0 1 0 5 2H4a2 2 0 0 0-2 2v5a6 6 0 0 0 6 6 6 6 0 0 0 6-6V4a2 2 0 0 0-2-2h-1a.2.2 0 1 0 .3.3"/><path d="M8 15v1a6 6 0 0 0 6 6 6 6 0 0 0 6-6v-4"/><circle cx="20" cy="10" r="2"/>',
        heart: '<path d="M20.8 4.6a5.5 5.5 0 0 0-7.8 0L12 5.7l-1-1.1a5.5 5.5 0 0 0-7.8 7.8l1 1L12 21l7.8-7.6 1-1a5.5 5.5 0 0 0 0-7.8z"/>',
        pill: '<path d="m10.5 20.5 10-10a4.95 4.95 0 1 0-7-7l-10 10a4.95 4.95 0 1 0 7 7Z"/><path d="m8.5 8.5 7 7"/>',
        building: '<rect x="4" y="2" width="16" height="20" rx="2"/><path d="M9 22v-4h6v4M8 6h.01M16 6h.01M8 10h.01M16 10h.01M8 14h.01M16 14h.01"/>',
        mail: '<rect x="2" y="4" width="20" height="16" rx="2"/><path d="m22 7-10 6L2 7"/>',
        phone: '<path d="M22 16.92v3a2 2 0 0 1-2.18 2 19.8 19.8 0 0 1-8.63-3.07 19.5 19.5 0 0 1-6-6 19.8 19.8 0 0 1-3.07-8.67A2 2 0 0 1 4.11 2h3a2 2 0 0 1 2 1.72c.13.96.36 1.9.7 2.81a2 2 0 0 1-.45 2.11L8.09 9.91a16 16 0 0 0 6 6l1.27-1.27a2 2 0 0 1 2.11-.45c.91.34 1.85.57 2.81.7A2 2 0 0 1 22 16.92z"/>',
        check: '<path d="M20 6 9 17l-5-5"/>',
        x: '<path d="M18 6 6 18M6 6l12 12"/>',
        eye: '<path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7-10-7-10-7z"/><circle cx="12" cy="12" r="3"/>',
        eyeoff: '<path d="M17.94 17.94A10.9 10.9 0 0 1 12 19c-6.5 0-10-7-10-7a18.5 18.5 0 0 1 5.06-5.94"/><path d="M9.9 4.24A10.7 10.7 0 0 1 12 4c6.5 0 10 7 10 7a18.5 18.5 0 0 1-2.16 3.19"/><path d="M1 1l22 22"/>',
        lock: '<rect x="3" y="11" width="18" height="11" rx="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/>',
        shield: '<path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/>',
        chart: '<path d="M3 3v18h18"/><path d="M7 14v4M12 10v8M17 6v12"/>',
        cart: '<circle cx="9" cy="21" r="1"/><circle cx="20" cy="21" r="1"/><path d="M1 1h4l2.7 13.4a2 2 0 0 0 2 1.6h9.7a2 2 0 0 0 2-1.6L23 6H6"/>',
        dollar: '<path d="M12 2v20M17 5H9.5a3.5 3.5 0 0 0 0 7h5a3.5 3.5 0 0 1 0 7H6"/>',
        bell: '<path d="M18 8a6 6 0 0 0-12 0c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/>',
        filter: '<path d="M22 3H2l8 9.46V19l4 2v-8.54L22 3z"/>',
        download: '<path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><path d="m7 10 5 5 5-5"/><path d="M12 15V3"/>',
        menu: '<path d="M3 6h18M3 12h18M3 18h18"/>',
        chevron: '<path d="m9 18 6-6-6-6"/>'
      };

      function pickIconMarkup(name) {
        const n = String(name || '').toLowerCase();
        if (n.includes('layout') || n.includes('dashboard') || n.includes('grid')) return ICON_PATHS.dashboard;
        if (n.includes('home')) return ICON_PATHS.home;
        if (n.includes('users') || n.includes('group') || n.includes('team')) return ICON_PATHS.users;
        if (n.includes('user')) return ICON_PATHS.user;
        if (n.includes('calendar')) return ICON_PATHS.calendar;
        if (n.includes('clock') || n.includes('time')) return ICON_PATHS.clock;
        if (n.includes('plus') || n.includes('add')) return ICON_PATHS.plus;
        if (n.includes('edit') || n.includes('pencil') || n.includes('pen')) return ICON_PATHS.edit;
        if (n.includes('trash') || n.includes('delete')) return ICON_PATHS.trash;
        if (n.includes('search')) return ICON_PATHS.search;
        if (n.includes('setting') || n.includes('cog')) return ICON_PATHS.settings;
        if (n.includes('logout') || n.includes('signout')) return ICON_PATHS.logout;
        if (n.includes('login') || n.includes('signin')) return ICON_PATHS.login;
        if (n.includes('steth') || n.includes('doctor') || n.includes('activity')) return ICON_PATHS.medical;
        if (n.includes('heart')) return ICON_PATHS.heart;
        if (n.includes('pill') || n.includes('rx') || n.includes('med')) return ICON_PATHS.pill;
        if (n.includes('file') || n.includes('clipboard') || n.includes('doc') || n.includes('record')) return ICON_PATHS.file;
        if (n.includes('build') || n.includes('office') || n.includes('clinic')) return ICON_PATHS.building;
        if (n.includes('mail')) return ICON_PATHS.mail;
        if (n.includes('phone') || n.includes('call')) return ICON_PATHS.phone;
        if (n.includes('check')) return ICON_PATHS.check;
        if (n === 'x' || n.includes('close') || n.includes('xcircle')) return ICON_PATHS.x;
        if (n.includes('eyeoff')) return ICON_PATHS.eyeoff;
        if (n.includes('eye')) return ICON_PATHS.eye;
        if (n.includes('lock')) return ICON_PATHS.lock;
        if (n.includes('shield')) return ICON_PATHS.shield;
        if (n.includes('chart') || n.includes('trend') || n.includes('analytics')) return ICON_PATHS.chart;
        if (n.includes('cart') || n.includes('bag') || n.includes('order')) return ICON_PATHS.cart;
        if (n.includes('dollar') || n.includes('credit') || n.includes('pay') || n.includes('wallet')) return ICON_PATHS.dollar;
        if (n.includes('bell') || n.includes('notif')) return ICON_PATHS.bell;
        if (n.includes('filter')) return ICON_PATHS.filter;
        if (n.includes('download')) return ICON_PATHS.download;
        if (n.includes('menu')) return ICON_PATHS.menu;
        if (n.includes('chevron') || n.includes('arrow')) return ICON_PATHS.chevron;
        return '<rect x="5" y="5" width="14" height="14" rx="3"/>';
      }

      const lucideProxy = new Proxy({ __esModule: true }, {
        get: function (target, prop) {
          if (prop === '__esModule') return true;
          if (prop === 'default') return target;
          if (prop === 'then' || typeof prop === 'symbol') return undefined;
          const markup = pickIconMarkup(prop);
          return function IconStub(props) {
            const p = props || {};
            const sz = p.size || 16;
            const cls = p.className ? ('inline-block shrink-0 ' + p.className) : 'w-4 h-4 inline-block shrink-0';
            return React.createElement('svg', {
              className: cls,
              width: sz,
              height: sz,
              style: { width: sz, height: sz },
              viewBox: '0 0 24 24',
              fill: 'none',
              stroke: 'currentColor',
              strokeWidth: 2,
              strokeLinecap: 'round',
              strokeLinejoin: 'round',
              'aria-hidden': true,
              dangerouslySetInnerHTML: { __html: markup }
            });
          };
        }
      });

      function findFileKey(candidate) {
        const lower = candidate.toLowerCase();
        const keys = Object.keys(files);
        for (const k of keys) {
          if (k === candidate || k.toLowerCase() === lower) return k;
        }
        return null;
      }

      function resolvePath(fromPath, request) {
        if (!request.startsWith('.')) return null;
        const baseParts = fromPath.split('/');
        baseParts.pop();
        const reqParts = request.split('/');
        for (const p of reqParts) {
          if (p === '.' || p === '') continue;
          if (p === '..') baseParts.pop();
          else baseParts.push(p);
        }
        const joined = baseParts.join('/');
        const candidates = [
          joined,
          joined + '.jsx',
          joined + '.js',
          joined + '.tsx',
          joined + '.ts',
          joined + '/index.jsx',
          joined + '/index.js'
        ];
        for (const c of candidates) {
          const found = findFileKey(c);
          if (found) return found;
        }
        return null;
      }

      function loadModule(path) {
        if (moduleCache[path]) return moduleCache[path].exports;
        const code = files[path];
        if (typeof code !== 'string') {
          throw new Error('Module not found: ' + path);
        }
        const mod = { exports: {} };
        moduleCache[path] = mod;

        const transformed = Babel.transform(code, {
          filename: path,
          presets: [
            ['env', { modules: 'commonjs' }],
            ['react', { runtime: 'classic' }]
          ]
        }).code;

        function localRequire(req) {
          if (req === 'react') return React;
          if (req === 'react-dom' || req === 'react-dom/client') return ReactDOM;
          if (req === 'lucide-react') return lucideProxy;
          if (req.endsWith('.css')) return {};
          const resolved = resolvePath(path, req);
          if (resolved) return loadModule(resolved);
          return function MissingModuleFallback() { return null; };
        }

        const fn = new Function('require', 'module', 'exports', 'React', transformed);
        fn(localRequire, mod, mod.exports, React);
        return mod.exports;
      }

      function resolveComponent(mod) {
        if (typeof mod === 'function') return mod;
        if (mod && typeof mod.default === 'function') return mod.default;
        if (mod && mod.default && typeof mod.default.default === 'function') return mod.default.default;
        if (mod && typeof mod.App === 'function') return mod.App;
        if (mod && typeof mod === 'object') {
          const fn = Object.values(mod).find(function (v) { return typeof v === 'function'; });
          if (fn) return fn;
        }
        return null;
      }

      try {
        const rootEl = document.getElementById('root');
        const errEl = document.getElementById('nori-error');
        let selfMounted = false;
        const origCreateRoot = ReactDOM.createRoot;
        ReactDOM.createRoot = function () {
          selfMounted = true;
          return origCreateRoot.apply(this, arguments);
        };
        const entry = ['src/App.jsx', 'src/App.js', 'src/App.tsx', 'App.jsx'].map(findFileKey).find(Boolean);
        if (!entry) {
          showError('Could not find src/App.jsx in generated files.');
          return;
        }
        const appMod = loadModule(entry);
        ReactDOM.createRoot = origCreateRoot;
        if (selfMounted || (rootEl && rootEl.hasChildNodes())) {
          if (errEl) { errEl.style.display = 'none'; errEl.textContent = ''; }
          return;
        }
        const App = resolveComponent(appMod);
        if (!App) {
          showError('Could not find a valid React component export in ' + entry);
          return;
        }
        if (errEl) { errEl.style.display = 'none'; errEl.textContent = ''; }
        const root = ReactDOM.createRoot(rootEl);
        root.render(React.createElement(App));
      } catch (err) {
        showError(err);
      }
    })();
  </script>
</body>
</html>`
}
