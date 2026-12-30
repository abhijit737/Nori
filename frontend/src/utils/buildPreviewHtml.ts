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

      // Minimal proxy for lucide-react icons so generated imports never crash.
      const lucideProxy = new Proxy({ __esModule: true }, {
        get: function (target, prop) {
          if (prop === '__esModule') return true;
          if (prop === 'default') return target;
          if (prop === 'then' || typeof prop === 'symbol') return undefined;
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
              'aria-hidden': true
            }, React.createElement('circle', { cx: 12, cy: 12, r: 9 }),
               React.createElement('path', { d: 'M12 8v8M8 12h8' }));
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
