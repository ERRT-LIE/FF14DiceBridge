// 检查 GitHub 设备码输入页的 DOM（找真正的输入框 / 按钮）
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
  await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
  let id = 0; const pending = new Map();
  ws.onmessage = (e) => { const m = JSON.parse(e.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } };
  const send = (method, params = {}) => new Promise((r) => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  const ev = async (expr) => { const r = await send('Runtime.evaluate', { expression: `(function(){${expr}})()`, returnByValue: true, awaitPromise: true }); return r.result?.result?.value; };

  await send('Page.enable');
  await send('Page.navigate', { url: 'https://github.com/login/device' });
  await sleep(4500);

  if (/select_account/.test(await ev('return location.href;'))) {
    await ev(`const b=[...document.querySelectorAll('button,input[type=submit]')].find(x=>/continue|继续/i.test(x.innerText||x.value||'')); if(b)b.click(); return 1;`);
    await sleep(3500);
  }

  console.log('url =', await ev('return location.href;'));
  console.log('inputs =', await ev(`return JSON.stringify([...document.querySelectorAll('input')].map(i=>({name:i.name,id:i.id,type:i.type,ph:i.placeholder,aria:i.getAttribute('aria-label'),max:i.maxLength})));`));
  console.log('buttons =', await ev(`return JSON.stringify([...document.querySelectorAll('button,input[type=submit]')].map(b=>({text:(b.innerText||b.value||'').trim().slice(0,40),type:b.type})));`));
  console.log('forms =', await ev(`return JSON.stringify([...document.querySelectorAll('form')].map(f=>({action:f.action,method:f.method,fields:[...f.elements].map(e=>e.name||e.id).filter(Boolean)})));`));
  console.log('text =', ((await ev('return document.body.innerText.replace(/\\s+/g," ").slice(0,300);')) || ''));
  ws.close();
})();
