// 检查 Edge（CDP 9222）里的 GitHub 登录状态（显式 Page.navigate + 分步报告）
const PORT = 9222;
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function httpJson(path, method = 'GET') {
  return new Promise((resolve, reject) => {
    const req = require('http').request(
      { host: '127.0.0.1', port: PORT, path, method, headers: { 'Content-Length': 0 } },
      (res) => {
        let d = '';
        res.on('data', (c) => (d += c));
        res.on('end', () => { try { resolve(JSON.parse(d)); } catch { resolve({ raw: d }); } });
      }
    );
    req.on('error', reject);
    req.end();
  });
}

(async () => {
  const created = await httpJson('/json/new?about:blank', 'PUT');
  if (!created.webSocketDebuggerUrl) { console.log('新建标签失败', JSON.stringify(created).slice(0, 200)); process.exit(1); }
  const ws = new WebSocket(created.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });

  let id = 0;
  const pending = new Map();
  ws.onmessage = (ev) => {
    const m = JSON.parse(ev.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); }
  };
  const send = (method, params = {}) => new Promise((res) => { const i = ++id; pending.set(i, res); ws.send(JSON.stringify({ id: i, method, params })); });
  const evaluate = async (expr) => {
    const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true });
    return r.result?.result?.value ?? r.result?.exceptionDetails?.text;
  };

  await send('Page.enable');
  await send('Page.navigate', { url: 'https://github.com' });
  await sleep(8000);
  console.log('url      =', await evaluate('location.href'));
  console.log('title    =', await evaluate('document.title'));
  console.log('body     =', (await evaluate('document.body ? document.body.innerText.slice(0,150) : "(no body)"') || '').replace(/\s+/g, ' '));

  // 用页面上下文直接问 API：带着浏览器 cookie
  const api = await evaluate(`(async () => {
    try {
      const r = await fetch('https://api.github.com/user', { headers: { 'Accept': 'application/vnd.github+json' } });
      if (r.status !== 200) return 'api_status=' + r.status;
      const j = await r.json();
      return 'login=' + j.login;
    } catch (e) { return 'api_error=' + e.message; }
  })()`);
  console.log('session  =', api);
  ws.close();
})();
