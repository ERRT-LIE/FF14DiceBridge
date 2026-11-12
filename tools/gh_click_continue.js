// 处理设备流里「选择账号 / 继续」这一步，然后等结果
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
  const list = await httpJson('/json/list');
  const page = (Array.isArray(list) ? list : []).find((t) => t.type === 'page' && /login\/device/.test(t.url));
  if (!page) { console.log('找不到设备页，现有标签:', (list || []).map((t) => t.url).join(' | ')); process.exit(1); }

  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0; const pending = new Map();
  ws.onmessage = (e) => { const m = JSON.parse(e.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m); pending.delete(m.id); } };
  const send = (method, params = {}) => new Promise((r) => { const i = ++id; pending.set(i, r); ws.send(JSON.stringify({ id: i, method, params })); });
  const ev = async (expr) => { const r = await send('Runtime.evaluate', { expression: `(function(){${expr}})()`, returnByValue: true, awaitPromise: true }); return r.result?.result?.value; };

  console.log('url  =', await ev('return location.href;'));
  const clicked = await ev(`
    const btns = [...document.querySelectorAll('button, input[type="submit"], a.btn')];
    const pick = btns.find(b => /continue as|继续|continue|授权|authorize/i.test((b.innerText || b.value || '')));
    if (!pick) return { ok:false, texts: btns.map(b => (b.innerText||b.value||'').trim()).filter(Boolean).slice(0,8) };
    pick.click();
    return { ok:true, clicked:(pick.innerText || pick.value || '').trim() };
  `);
  console.log('click =', JSON.stringify(clicked));
  await sleep(5000);
  console.log('url2  =', await ev('return location.href;'));
  console.log('text2 =', (await ev('return (document.body||{}).innerText ? document.body.innerText.replace(/\\s+/g," ").slice(0,200) : "";')) || '');
  ws.close();
})();
