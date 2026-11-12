// 直接看 /dashboard 的登录态（不要用跨域 fetch 判断）
const PORT = 9222;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function httpJson(path, method = 'GET') {
  return new Promise((resolve, reject) => {
    const req = require('http').request(
      { host: '127.0.0.1', port: PORT, path, method, headers: { 'Content-Length': 0 } },
      (res) => { let d = ''; res.on('data', (c) => (d += c)); res.on('end', () => { try { resolve(JSON.parse(d)); } catch { resolve({ raw: d }); } }); }
    );
    req.on('error', reject); req.end();
  });
}

(async () => {
  const t = await httpJson('/json/new?about:blank', 'PUT');
  const ws = new WebSocket(t.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });

  let id = 0; const pending = new Map();
  ws.onmessage = (ev) => { const m = JSON.parse(ev.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } };
  const send = (method, params = {}) => new Promise((res) => { const i = ++id; pending.set(i, res); ws.send(JSON.stringify({ id: i, method, params })); });
  const ev = async (expr) => { const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true }); return r.result?.result?.value ?? r.result?.exceptionDetails?.text; };

  await send('Page.enable');
  await send('Page.navigate', { url: 'https://github.com/dashboard' });
  await sleep(9000);

  console.log('url    =', await ev('location.href'));
  console.log('title  =', await ev('document.title'));
  console.log('cookie =', await ev('document.cookie.slice(0,180)'));
  console.log('text   =', (await ev('document.body ? document.body.innerText.replace(/\\s+/g," ").slice(0,220) : ""') || ''));
  ws.close();
})();
